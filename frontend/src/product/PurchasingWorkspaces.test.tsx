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
import { choice } from './purchasing-list'
import { clearNewRecord } from './new-record-vessel'
import type { Choice, ExchangeRate, Limits, LimitSet, Offer, Order, Orders, Requisition, Requisitions, Rfq, Rfqs, StockBalance, StockBalances, StockLocation, StockLocations, Supplier, Suppliers, SupplyVessel } from './purchasing-api'

// NP-12: the seven purchasing and stock pages against a mocked API. Synthetic ids and fictional names only.
const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`
const ship = id(1), otherShip = id(2), part = id(3), store = id(4), alpha = id(5), beta = id(6), requisitionId = id(7), rfqId = id(8), orderId = id(9), quoteA = id(10), quoteB = id(11), limitId = id(12), supplierId = id(13), person = id(14)
const at = '2026-12-10T08:00:00Z'
const vessels: SupplyVessel[] = [{ id: ship, code: 'SYN-1', name: 'Fictional One', kind: 'Ship', canWrite: true, status: 'Active' }, { id: otherShip, code: 'SYN-2', name: 'Fictional Two', kind: 'Tug', canWrite: false, status: 'Active' }]
const catalogItem = { id: part, code: 'FLT-1', name: 'Fictional filter', unit: 'pcs', active: true }
const location: StockLocation = { id: store, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', parentId: null, parent: null, code: 'ER', name: 'Engine store', status: 'Active', revision: 1, version: 1, canWrite: true, deactivateRefusal: null }
const locations: StockLocations = { schemaVersion: 'stock-locations.v1', items: [location], total: 1, page: 1, pageSize: 25, vessels, canWriteShore: false, showsShore: false, coverage: [] }
const balance: StockBalance = { locationId: store, locationCode: 'ER', locationName: 'Engine store', locationActive: true, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', itemId: part, item: catalogItem, balance: null, sequence: 0, minimum: '2', maximum: null, levelVersion: 3, state: 'NO_MOVEMENT', canWrite: true }
const balances: StockBalances = { schemaVersion: 'stock-balances.v1', items: [balance], total: 1, page: 1, pageSize: 25, vessels, canWriteShore: false, showsShore: false, coverage: [] }
const supplier: Supplier = { id: supplierId, content: { code: 'ALPHA', name: 'Fictional Alpha', currency: 'EUR', categories: [], contacts: [], notes: null }, status: 'Active', statusReason: null, statusChangedAt: null, fromList: false, revision: 1, version: 1 }
const suppliers: Suppliers = { schemaVersion: 'suppliers.v1', items: [supplier], total: 1, page: 1, pageSize: 25, list: null, currencies: ['EUR', 'USD'], canWrite: true }
const requisition: Requisition = { id: requisitionId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', number: 'PR-1', title: 'Filters', notes: null, state: 'DRAFT', origin: 'MANUAL', originId: null,
  lines: [{ lineNo: 1, itemId: part, itemCode: 'FLT-1', itemName: 'Fictional filter', description: null, quantity: null, unit: 'pcs', neededBy: null, urgency: 'ROUTINE', costCentre: null, notes: null, ordered: '0', accepted: '0' }], missing: ['lines[0].quantity'], revision: 1, version: 4, createdBy: person, approvedBy: null, approvedAt: null,
  savedAt: at, canEdit: true, steps: [{ action: 'SUBMIT', refusal: 'required_fields_missing' }, { action: 'APPROVE', refusal: 'invalid_state' }, { action: 'CANCEL', refusal: null }], canQuote: false, history: [] }
const requisitions: Requisitions = { schemaVersion: 'purchase-requisitions.v1', items: [requisition], total: 1, page: 1, pageSize: 25, urgencies: ['ROUTINE', 'URGENT', 'CRITICAL'], vessels, coverage: [] }
const refs = [{ id: alpha, code: 'ALPHA', name: 'Fictional Alpha', status: 'Active', currency: 'EUR' }, { id: beta, code: 'BETA', name: 'Fictional Beta', status: 'Active', currency: 'USD' }]
const offer = (patch: Partial<Offer>): Offer => ({ quotationId: quoteA, supplierId: alpha, price: '10.50', currency: 'EUR', leadTimeDays: 5, remarks: null, state: 'COMPARABLE', comparedPrice: '10.50', rateId: null, lowest: true, ...patch })
const quotation = (q: string, supplier: string, currency: string) => ({ id: q, supplierId: supplier, sequence: 1, current: true, reference: 'Q-1', currency, validUntil: '2027-01-31', remarks: null, actorId: person, recordedAt: at })
const rfq: Rfq = { id: rfqId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', number: 'RFQ-1', requisitionId, requisitionNumber: 'PR-1', state: 'SENT', dueOn: null, comparisonCurrency: 'EUR', notes: null, suppliers: refs,
  lines: [{ lineNo: 1, itemId: part, description: 'Fictional filter', quantity: '4', unit: 'pcs', neededBy: null, comparisonCurrency: 'EUR', complete: false, offers: [offer({}), offer({ quotationId: quoteB, supplierId: beta, price: '9.00', currency: 'USD', state: 'NO_RATE', comparedPrice: null, lowest: false })], award: null }], pricesWithheld: false,
  quotations: [quotation(quoteA, alpha, 'EUR'), quotation(quoteB, beta, 'USD')], revision: 2, version: 6, createdBy: person, savedAt: at, canEdit: false, canQuote: true, canAward: true, canOrder: false, steps: [{ action: 'CANCEL', refusal: null }], history: [] }
const rfqs: Rfqs = { schemaVersion: 'purchase-rfqs.v1', items: [rfq], total: 1, page: 1, pageSize: 25, currencies: ['EUR', 'USD'], vessels, coverage: [] }
const order: Order = { id: orderId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', number: 'PO-1', orderRevision: 1, state: 'SUBMITTED', rfqId, rfqNumber: 'RFQ-1', requisitionId, requisitionNumber: 'PR-1', supplier: refs[0], currency: 'EUR', total: '42.00', pricesWithheld: false, sum: null, related: null, deliveryPlace: null, deliveryOn: null, terms: null,
  lines: [{ lineNo: 1, itemId: part, description: 'Fictional filter', unit: 'pcs', quantity: '4', unitPrice: '10.50', total: '42.00', accepted: '0', damaged: '0', excess: '0', takeOver: '0', outstanding: '4', acceptedValue: '0', requiresMaterialDeclaration: true, requiresConformityDeclaration: false, quotationId: quoteA, quotationReference: 'Q-1' }],
  receipts: [], revision: 2, version: 8, createdBy: person, approvedBy: null, approvedAt: null, limitSetId: null, issuedAt: null, savedAt: at, canEdit: false, receiveRefusal: 'order_not_issued', steps: [{ action: 'APPROVE', refusal: 'approval_limits_not_configured' }, { action: 'ISSUE', refusal: 'invalid_state' }, { action: 'CANCEL', refusal: null }], history: [] }
const orders: Orders = { schemaVersion: 'purchase-orders.v1', items: [order], total: 1, page: 1, pageSize: 25, receiptTolerancePercent: '5', discrepancyReasons: ['PARTIAL_DELIVERY', 'DAMAGED_IN_TRANSIT'], limitsApproved: false, vessels, coverage: [] }
const limitSet: LimitSet = { id: limitId, revision: 1, state: 'DRAFT', content: { title: 'Limits', basis: 'Fictional procedure', limits: [{ role: 'master', vesselId: null, currency: 'EUR', maximumAmount: '1000' }], receiptTolerancePercent: null }, provenance: 'User', actorId: person, savedAt: at, approvedBy: null, approvedAt: null, approvalReason: null,
  endedBy: null, endedAt: null, endReason: null, version: 2, canEdit: true, approveRefusal: 'separation_of_duties', withdrawRefusal: null }
const limits: Limits = { schemaVersion: 'purchase-approval-limits.v1', items: [limitSet], roles: ['master'], currencies: ['EUR'], vessels: [{ id: ship, code: 'SYN-1', name: 'Fictional One', companyId: id(98) }], canDraft: true, canApprove: true }

const choices = (...items: Choice[]) => ({ schemaVersion: 'supply-choices.v1', items, total: items.length })
const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
let calls: { path: string; method: string; body: Record<string, unknown>; key: string | null; csrf: string | null }[] = [], reads: Record<string, unknown> = {}, asked: string[] = [], refuse: Response | null = null
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; asked = []; refuse = null
  reads = { 'purchasing/suppliers': suppliers, 'stock/locations': locations, 'stock/balances': balances, 'purchasing/requisitions': requisitions, ['purchasing/requisitions/' + requisitionId]: requisition, 'purchasing/rfqs': rfqs, ['purchasing/rfqs/' + rfqId]: rfq,
    'purchasing/orders': orders, ['purchasing/orders/' + orderId]: order, 'purchasing/approval-limits': limits, 'stock/movements': { schemaVersion: 'stock-movements.v1', items: [], total: 0, page: 1, pageSize: 50 }, 'stock/spare-links': { schemaVersion: 'spare-stock-links.v1', items: [], total: 0, page: 1, pageSize: 100 },
    ['purchasing/suppliers/' + supplierId]: supplier, ['stock/locations/' + store]: location, [`stock/balances/${store}/${part}`]: balance, 'purchasing/exchange-rates': { schemaVersion: 'exchange-rates.v1', items: [], total: 0, page: 1, pageSize: 25, currencies: ['EUR', 'USD'], canWrite: true },
    'purchasing/choices/parts': choices(choice(part, 'FLT-1', 'Fictional filter', { unit: 'pcs' })), 'purchasing/choices/locations': choices(choice(store, 'ER', 'Engine store', { vesselId: ship, vesselCode: 'SYN-1' })) }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: person, tenantId: id(99), csrfToken: 'synthetic-only' })
    const path = url.replace(/^.*\/api\/v1\//, '')
    if (init?.method && init.method !== 'GET') { const headers = new Headers(init.headers); calls.push({ path, method: init.method, body: JSON.parse(String(init.body)), key: headers.get('Idempotency-Key'), csrf: headers.get('X-CSRF-TOKEN') }); return refuse ?? json({ id: id(50), version: 1 }) }
    asked.push(path); const found = reads[path.split('?')[0]]; return found ? json(found) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string) => history.replaceState(null, '', '/app/' + path)
const saveButton = () => screen.getByRole('button', { name: 'Save' }) as HTMLButtonElement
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

// QA-007 (UAT 30.12.2026): New of a vessel list opens the create form with the vessel as its first field (before the requisition or the
// award an RFQ or an order starts from); an existing record never shows it.
describe('QA-007 new record vessel', () => {
  afterEach(() => clearNewRecord())
  it.each([
    ['purchase-requisitions', <PurchaseRequisitionWorkspace key="r"/>, null], ['purchase-rfqs', <PurchaseRfqWorkspace key="q"/>, 'rq-requisition'],
    ['purchase-orders', <PurchaseOrderWorkspace key="o"/>, 'po-source'], ['stock-locations', <StockLocationsWorkspace key="l"/>, null],
  ])('%s', async (path, page, picker) => {
    const user = userEvent.setup(); open(path); render(page)
    await user.click(await screen.findByRole('button', { name: /^New/ }))
    const field = await screen.findByTestId('new-record-vessel')
    expect(screen.getAllByTestId('new-record-vessel')).toHaveLength(1)
    expect(field).toHaveTextContent('SYN-1'); expect(window.location.search).toContain(`vessel=${ship}`)
    if (picker) expect(field.compareDocumentPosition(document.getElementById(picker)!) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
  })
  it('an open record has no vessel field of New', async () => {
    open('purchase-rfqs/' + rfqId); render(<PurchaseRfqWorkspace/>)
    await screen.findAllByText('RFQ-1'); expect(screen.queryByTestId('new-record-vessel')).toBeNull()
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
    await userEvent.type(await screen.findByLabelText(/Counted/), '7.5'); await waitFor(() => expect(saveButton().disabled).toBe(false)); await userEvent.click(saveButton())
    const call = await sent()
    expect(call).toMatchObject({ path: `stock/movements?vesselId=${ship}`, method: 'POST', csrf: 'synthetic-only', body: { kind: 'STOCKTAKE', locationId: store, itemId: part, quantity: '7.5', expectedSequence: 0, toLocationId: null, workOrderId: null, reason: null } })
    expect(call.key).toBeTruthy()
  })
  it('says in words why a movement was refused and keeps the form', async () => {
    refuse = json({ code: 'negative_stock', title: 'x', status: 409 }, 409)
    open(`stock-ledger/new?location=${store}&item=${part}`); render(<StockLedgerWorkspace/>)
    await userEvent.selectOptions(await screen.findByLabelText(/^Movement/), 'ISSUE'); await userEvent.type(screen.getByLabelText(/^Quantity/), '3'); await waitFor(() => expect(saveButton().disabled).toBe(false)); await userEvent.click(saveButton())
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
  it('keeps Save open on an untouched form, names the empty title and line on Save and sends nothing (UXF-10)', async () => {
    open(`purchase-requisitions/new?vessel=${ship}`); render(<PurchaseRequisitionWorkspace/>)
    const save = await screen.findByRole('button', { name: 'Save' }) as HTMLButtonElement
    expect(save.disabled).toBe(false)
    await userEvent.click(save)
    const summary = document.querySelector('.form-error-summary')!
    expect(summary.textContent).toMatch(/Title/); expect(summary.textContent).toMatch(/Description/)
    expect(document.activeElement).toBe(summary)
    expect(screen.getByLabelText(/^Title/).getAttribute('aria-invalid')).toBe('true')
    expect(calls).toHaveLength(0)
    // A field leaves the summary as soon as it is filled.
    await userEvent.type(screen.getByLabelText(/^Title/), 'Paint')
    await waitFor(() => expect(document.querySelector('.form-error-summary')?.textContent ?? '').not.toMatch(/Title/))
    expect(screen.getByLabelText(/^Title/).getAttribute('aria-invalid')).toBeNull()
  })
  it('keeps Award open and names the line when no offer is chosen (UXF-10)', async () => {
    open('purchase-rfqs/' + rfqId); render(<PurchaseRfqWorkspace/>)
    const award = await screen.findByRole('button', { name: 'Choose' }) as HTMLButtonElement
    expect(award.disabled).toBe(false)
    await userEvent.click(award)
    expect(document.querySelector('.form-error-summary')?.textContent).toContain('1. Fictional filter')
    expect(calls).toHaveLength(0)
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
    reads['purchasing/orders/' + orderId] = { ...order, state: 'ISSUED', issuedAt: at, receiveRefusal: null }
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>)
    const form = await screen.findByRole('form', { name: 'Record a receipt' })
    await waitFor(() => expect((within(form).getByLabelText('Location') as HTMLInputElement).value).toContain('Engine store')); expect(form.textContent).toContain('at most 5 %')
    await userEvent.type(within(form).getByLabelText(/^Received \(/), '3'); await userEvent.type(within(form).getByLabelText(/^Damaged \(/), '1'); await userEvent.selectOptions(within(form).getByLabelText(/^Reason/), 'DAMAGED_IN_TRANSIT'); await userEvent.click(within(form).getByRole('button', { name: 'Save' }))
    expect(await sent()).toMatchObject({ path: `purchasing/orders/${orderId}/receipts?vesselId=${ship}`, body: { expectedVersion: 8, locationId: store, lines: [{ lineNo: 1, received: '3', damaged: '1', reasonCode: 'DAMAGED_IN_TRANSIT', note: null }] } })
  })
  it('does not let the author approve the limits', async () => {
    open('purchase-approval-limits/' + limitId); render(<PurchaseLimitWorkspace/>)
    expect((await screen.findByRole('button', { name: 'Approve' }) as HTMLButtonElement).disabled).toBe(true)
    expect(document.getElementById('step-APPROVE')?.textContent?.length).toBeGreaterThan(20)
  })
})

describe('NP-12 records beyond the first page', () => {
  it('asks the server for the page, the search and the vessel and counts what is not shown', async () => {
    reads['stock/balances'] = { ...balances, total: 520 }
    open(`stock-ledger?q=filter&page=3&f.vessel=${ship}&f.state=BELOW_MINIMUM`); render(<StockLedgerWorkspace/>)
    expect((await screen.findAllByText(/520/)).length).toBeGreaterThan(0)
    const query = new URLSearchParams(asked.find(p => p.startsWith('stock/balances?'))!.split('?')[1]); expect(Object.fromEntries(query)).toEqual({ page: '3', pageSize: '25', q: 'filter', vesselId: ship, state: 'BELOW_MINIMUM' })
  })
  it('opens a balance by its own address, whatever the list holds, and never calls an unread one uncounted', async () => {
    reads['stock/balances'] = { ...balances, items: [], total: 0 }; reads[`stock/balances/${store}/${part}`] = { ...balance, balance: '7', sequence: 9, state: 'WITHIN_LIMITS' }
    open(`stock-ledger/${store}?item=${part}`); const { unmount } = render(<StockLedgerWorkspace/>)
    expect(document.querySelector('[data-state="NO_MOVEMENT"]')).toBeNull(); expect(within(await screen.findByRole('region', { name: 'Details' })).getByText('7 pcs')).toBeTruthy(); unmount()
    delete reads[`stock/balances/${store}/${part}`]; render(<StockLedgerWorkspace/>); expect(await within(screen.getByRole('main')).findByRole('alert')).toBeTruthy(); expect(document.querySelector('[data-state="NO_MOVEMENT"]')).toBeNull()
  })
  it('searches a choice on the server, says how many there are and takes one with the keyboard', async () => {
    reads['purchasing/choices/parts'] = { ...choices(choice(part, 'FLT-1', 'Fictional filter', { unit: 'pcs' })), total: 900 }
    open(`purchase-requisitions/new?vessel=${ship}`); render(<PurchaseRequisitionWorkspace/>)
    const item = await screen.findByRole('combobox', { name: /^Item/ }) as HTMLInputElement; await userEvent.type(item, 'filter'); expect(await screen.findByText(/^1 of 900 shown/)).toBeTruthy(); await waitFor(() => expect(asked).toContain('purchasing/choices/parts?q=filter'))
    await userEvent.keyboard('{Enter}'); expect(item.value).toContain('FLT-1'); expect((screen.getByLabelText(/^Unit/) as HTMLInputElement).value).toBe('pcs'); expect(screen.queryByRole('listbox')).toBeNull()
  })
})

describe('NP-12 decisions and prices', () => {
  it('takes the catalog part of a linked spare into the line of its proposal', async () => {
    const proposal = id(30); reads['purchasing/choices/spare-proposals'] = choices(choice(proposal, 'SP-9', 'Fictional seal', { unit: 'pcs', quantity: '4', itemId: part }))
    open(`purchase-requisitions/new?vessel=${ship}`); render(<PurchaseRequisitionWorkspace/>)
    await userEvent.selectOptions(await screen.findByLabelText(/^Origin/), 'CRITICAL_SPARE'); await userEvent.click(document.getElementById('pr-proposal')!); await userEvent.click(await screen.findByRole('option', { name: /SP-9/ })); await userEvent.click(saveButton())
    expect((await sent()).body).toMatchObject({ origin: { kind: 'CRITICAL_SPARE', id: proposal }, content: { lines: [{ itemId: part, description: null, quantity: '4', unit: null }] } })
  })
  it('shows the sum the approver decides on and what was not accepted', async () => {
    reads['purchasing/orders/' + orderId] = { ...order, lines: [{ ...order.lines[0], excess: '3' }], sum: { currency: 'EUR', amount: null, orders: [{ id: orderId, number: 'PO-1', state: 'SUBMITTED', currency: 'EUR', total: '42.00', converted: '42.00' }, { id: id(31), number: 'PO-2', state: 'ISSUED', currency: 'USD', total: '60.00', converted: null }] } } satisfies Order
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>)
    const sum = await screen.findByRole('region', { name: 'All orders of this requisition' }); expect(within(sum).getByText('PO-2')).toBeTruthy(); expect(within(sum).getByText('Cannot be calculated')).toBeTruthy(); expect(document.querySelector('[data-state="EXCESS"]')).toBeTruthy()
  })
  it('shows the approver other orders for the same goods and still offers the approval', async () => {
    reads['purchasing/orders/' + orderId] = { ...order, state: 'SUBMITTED', steps: [{ action: 'APPROVE', refusal: null }], related: { days: 90, total: 21, items: [{ id: id(32), number: 'PO-9', state: 'ISSUED', supplier: 'Other Fictional', sameSupplier: false, sameItems: ['Fictional filter'], currency: 'EUR', total: '30.00', savedAt: at }] } } satisfies Order
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>); const related = await screen.findByRole('region', { name: /^Other orders/ }); expect(within(related).getByText('PO-9')).toBeTruthy(); expect(within(related).getByText(/21/)).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Approve' }) as HTMLButtonElement).disabled).toBe(false)
  })
  it('takes excess over in one step and offers no second receipt for it', async () => {
    reads['purchasing/orders/' + orderId] = { ...order, state: 'PARTIALLY_RECEIVED', issuedAt: at, receiveRefusal: null, lines: [{ ...order.lines[0], itemId: part, excess: '2', takeOver: '2', outstanding: '2' }] } satisfies Order
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>); const form = await screen.findByRole('form', { name: /^Take over/ }); expect(within(form).getByText(/2 pcs/)).toBeTruthy(); expect(screen.queryByRole('form', { name: 'Record a receipt' })).toBeNull()
    await waitFor(() => expect((within(form).getByLabelText(/^Location/) as HTMLInputElement).value).toContain('Engine store')); await userEvent.click(within(form).getByRole('button', { name: /^Take over/ }))
    expect(await sent()).toMatchObject({ body: { expectedVersion: order.version, locationId: store } })
  })
  it('marks prices the server withheld', async () => {
    reads['purchasing/orders/' + orderId] = { ...order, total: null, pricesWithheld: true, state: 'ISSUED', receiveRefusal: 'separation_of_duties', lines: [{ ...order.lines[0], unitPrice: null, total: null, acceptedValue: null, quotationId: null, quotationReference: null }] } satisfies Order
    open('purchase-orders/' + orderId); const { unmount } = render(<PurchaseOrderWorkspace/>)
    expect((await screen.findAllByText('Withheld')).length).toBe(3); expect(document.querySelector('[data-state="receive-refused"]')?.textContent?.length).toBeGreaterThan(20); expect(screen.queryByRole('form', { name: 'Record a receipt' })).toBeNull(); unmount()
    reads['purchasing/rfqs/' + rfqId] = { ...rfq, pricesWithheld: true, quotations: [], canQuote: false, canAward: false, lines: [{ ...rfq.lines[0], offers: [] }] } satisfies Rfq
    open('purchase-rfqs/' + rfqId); render(<PurchaseRfqWorkspace/>); expect(within(await screen.findByRole('region', { name: 'Comparison' })).getByRole('note').getAttribute('data-state')).toBe('WITHHELD')
  })
  it('gives every exchange rate its own id and corrects one with a reason', async () => {
    const wrong: ExchangeRate = { id: id(40), fromCurrency: 'USD', toCurrency: 'EUR', rate: '9', rateOn: '2026-12-01', source: 'Fictional sheet', actorId: person, recordedAt: at, replacesId: null, reason: null, replacedById: null }
    reads['purchasing/exchange-rates'] = { schemaVersion: 'exchange-rates.v1', items: [wrong, { ...wrong, id: id(41), rate: '90', replacedById: wrong.id }], total: 2, page: 1, pageSize: 25, currencies: ['EUR', 'USD'], canWrite: true }
    open('purchase-rfqs/' + rfqId); render(<PurchaseRfqWorkspace/>); const region = await screen.findByRole('region', { name: /^Exchange rates/ }), save = () => userEvent.click(within(region).getByRole('button', { name: 'Save' }))
    await within(region).findByText('Replaced'); await userEvent.type(within(region).getByLabelText(/^Rate/), '0.9'); await userEvent.type(within(region).getByLabelText(/^Source/), 'Sheet'); await save(); await waitFor(() => expect(calls).toHaveLength(1))
    await userEvent.type(within(region).getByLabelText(/^Rate/), '0.8'); await save(); await waitFor(() => expect(calls).toHaveLength(2)); expect(calls[1].body.id).not.toBe(calls[0].body.id); expect(calls[0].body).toMatchObject({ replacesId: null, reason: null })
    await userEvent.click(within(region).getByRole('button', { name: /^Correct: USD EUR 9$/ })); expect((document.getElementById('ra-from') as HTMLSelectElement).disabled && (document.getElementById('ra-to') as HTMLSelectElement).disabled).toBe(true); const rate = within(region).getByLabelText(/^Rate/); await userEvent.clear(rate); await userEvent.type(rate, '0.9'); await userEvent.type(within(region).getByLabelText(/^Reason/), 'Typing error'); await save()
    await waitFor(() => expect(calls).toHaveLength(3)); expect(calls[2].body).toMatchObject({ replacesId: wrong.id, reason: 'Typing error', rate: '0.9' })
  })
  it.each([['purchase-requisitions', <PurchaseRequisitionWorkspace key="1"/>, 'Cancel record', requisitionId, 'purchasing-reason'], ['purchase-orders', <PurchaseOrderWorkspace key="2"/>, 'Cancel record', orderId, 'purchasing-reason'], ['purchase-rfqs', <PurchaseRfqWorkspace key="3"/>, 'Cancel record', rfqId, 'purchasing-reason'],
    ['supplier-master', <SupplierMasterWorkspace key="4"/>, 'Deactivate', supplierId, 'su-reason'], ['stock-locations', <StockLocationsWorkspace key="5"/>, 'Deactivate', store, 'sl-reason'], ['purchase-approval-limits', <PurchaseLimitWorkspace key="6"/>, 'Withdraw', limitId, 'purchasing-reason']])('ends a record from the toolbar of %s', async (path, page, name, record, reason) => {
    open(path); render(page); await userEvent.click(await screen.findByRole('radio')); const bar = document.querySelector('.entity-grid__selection')!, button = [...bar.querySelectorAll<HTMLButtonElement>('[data-command="retire"]')][0]; expect(button.textContent).toBe(name); expect(button.disabled).toBe(false); await userEvent.click(button)
    expect(window.location.pathname).toBe(`/app/${path}/${record}`); await waitFor(() => expect(document.activeElement?.id).toBe(reason)); expect(calls).toHaveLength(0)
  })
  it('disables the toolbar command with the reason the server gives', async () => {
    reads['purchasing/orders'] = { ...orders, items: [{ ...order, state: 'RECEIVED', steps: [{ action: 'CANCEL', refusal: 'order_has_receipts' }] }] }
    open('purchase-orders'); render(<PurchaseOrderWorkspace/>); await userEvent.click(await screen.findByRole('radio')); const button = document.querySelector<HTMLButtonElement>('.entity-grid__selection [data-command="retire"]')!; expect(button.disabled).toBe(true); expect(button.title.length).toBeGreaterThan(20)
  })
})

describe('NP-12 layout', () => {
  const above = (grid: Element) => { let node = grid; while (node.parentElement && !node.parentElement.querySelector('h1')) node = node.parentElement; return [...node.parentElement!.children].slice(0, [...node.parentElement!.children].indexOf(node)).filter(x => x.textContent) }
  it('keeps the title row and one visible note above the grid', async () => {
    reads['purchasing/orders'] = { ...orders, limitsApproved: false }; open('purchase-orders'); const first = render(<PurchaseOrderWorkspace/>)
    const note = (await screen.findByText(/^No approval limits are/)).closest('.purchasing-context')!; expect(note.closest('.sr-only')).toBeNull(); expect(above(document.querySelector('[data-slot="entity-grid"]')!)).toHaveLength(2); first.unmount()
    reads['purchasing/suppliers'] = { ...suppliers, list: { listId: id(50), revision: 1, pending: 2 } }; open('supplier-master'); render(<SupplierMasterWorkspace/>)
    expect((await screen.findByRole('button', { name: 'Take over from the list' })).closest('.enterprise-heading-actions')).toBeTruthy(); expect(document.querySelector('.purchasing-context [role="note"]')).toBeTruthy(); expect(above(document.querySelector('[data-slot="entity-grid"]')!)).toHaveLength(2)
  })
  it('shows the state of a record in the page, not only behind the info button', async () => {
    open('purchase-orders/' + orderId); render(<PurchaseOrderWorkspace/>); await screen.findByRole('heading', { level: 1 }); await waitFor(() => expect(document.querySelector('.purchasing-context')?.textContent).toBeTruthy())
  })
})

// PO6-D form action standard (UAT 23.12.2026 "Tedarikçiler": the buttons stood apart): Cancel · Save together in a bar fixed to the window.
describe('NP-12 supplier form actions', () => {
  it('puts Cancel and Save side by side at the end of a sticky bar that is a direct child of the form', async () => {
    open('supplier-master/' + supplierId + '/edit'); render(<SupplierMasterWorkspace/>)
    const bar = (await screen.findByRole('button', { name: 'Save' })).closest('[role="group"]') as HTMLElement
    expect(bar).toHaveClass('record-form-actions--sticky'); expect(bar.parentElement?.tagName).toBe('FORM')
    expect(within(bar).getAllByRole('button').map(b => b.textContent)).toEqual(['Cancel', 'Save'])
  })
})
