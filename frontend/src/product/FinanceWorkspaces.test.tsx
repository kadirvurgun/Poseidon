import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { FinanceBudgetWorkspace } from './FinanceBudgetWorkspace'
import { FinanceInvoiceWorkspace } from './FinanceInvoiceWorkspace'
import { SupplierPortalLinksWorkspace } from './SupplierPortalLinksWorkspace'
import { SupplierPortalPage } from './SupplierPortalPage'
import type { Budget, Budgets, Invoice, Invoices, PortalLink, PortalLinks, PortalView } from './finance-api'

// NP-13: finance and supplier portal pages against a mocked API. Synthetic ids, fictional names and a synthetic token only.
const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`
const ship = id(1), budgetId = id(2), invoiceId = id(3), supplierId = id(4), orderId = id(5), linkId = id(6), person = id(7)
const at = '2026-12-20T08:00:00Z'
const vessels = [{ id: ship, code: 'SYN-1', name: 'Fictional One', kind: 'Ship', canWrite: true, status: 'Active' }]
const budget: Budget = { id: budgetId, seriesId: budgetId, versionNo: 1, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', year: 2027, costCentre: 'ENGINE', currency: 'EUR', title: 'Fictional engine budget', notes: null, total: '1200.00', state: 'APPROVED',
  lines: [{ lineNo: 1, period: 1, category: 'SPARES', amount: '1200.00' }], periods: [{ period: 1, planned: '1200.00', actual: null }],
  use: { planned: '1200.00', committed: '300.00', actual: null, remaining: null, percent: null, unconverted: 2, committedHidden: false }, revision: 1, version: 3, createdBy: person, approvedBy: id(8), approvedAt: at, savedAt: at, canEdit: false, canRevise: true, steps: [], history: [] }
const budgets: Budgets = { schemaVersion: 'finance-budgets.v1', items: [budget], total: 1, page: 1, pageSize: 25, currencies: ['EUR'], vessels, canWriteShore: false, showsShore: false, coverage: [] }
const invoice: Invoice = { id: invoiceId, kind: 'PURCHASE', number: 'INV-1', vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', supplierId, supplierName: 'Fictional Alpha', orderId, orderNumber: 'PO-1', counterparty: null, externalNumber: 'A-100',
  issuedOn: '2026-12-18', dueOn: '2027-01-17', currency: 'EUR', total: '50.00', taxTotal: '0.00', costCentre: null, category: null, notes: null, state: 'SUBMITTED', origin: 'MANUAL', submissionId: null, baseState: 'NOT_CONFIGURED', baseCurrency: null, baseTotal: null, baseRate: null,
  lines: [{ lineNo: 1, description: 'Fictional filter', quantity: '4', unitPrice: '12.50', taxAmount: '0.00', amount: '50.00', orderLineNo: 1 }], missing: [],
  match: { state: 'UNKNOWN', lines: [{ lineNo: 1, orderLineNo: 1, state: 'UNKNOWN', findings: ['price_differs_tolerance_unknown'], orderedPrice: '10.50', accepted: '4', invoiced: '4' }], priceTolerancePercent: null, quantityTolerancePercent: null, pricesHidden: false },
  paid: '0.00', outstanding: '50.00', paymentState: 'UNPAID', overdue: false, payments: [], approvedBy: null, approvedAt: null, approvedMatch: null, overrideReason: null, revision: 1, version: 5, createdBy: person, savedAt: at, canEdit: false, canPay: false,
  steps: [{ action: 'APPROVE', refusal: 'separation_of_duties' }, { action: 'REJECT', refusal: null }], history: [] }
const invoices: Invoices = { schemaVersion: 'finance-invoices.v1', items: [invoice], total: 1, page: 1, pageSize: 25, kind: 'PURCHASE', methods: ['BANK_TRANSFER'], currencies: ['EUR'], toleranceApproved: false, vessels, canWriteShore: false, showsShore: false, coverage: [] }
const links: PortalLinks = { schemaVersion: 'supplier-portal-links.v1', items: [], total: 0, page: 1, pageSize: 1, linkDays: 30, canIssue: true }
const token = 'psp.1.c3ludGhldGljLW9ubHktbm90LWEtc2VjcmV0'
const issued: PortalLink = { id: linkId, supplierId, supplierCode: 'ALPHA', supplierName: 'Fictional Alpha', expiresAt: '2027-01-19T08:00:00Z', allowQuotes: true, allowInvoices: false, note: null, state: 'ACTIVE', createdBy: person, createdAt: at,
  revokedBy: null, revokedAt: null, revokeReason: null, revision: 1, version: 1, canRevoke: true, token }
const view: PortalView = { schemaVersion: 'supplier-portal.v1', supplierName: 'Fictional Alpha', expiresAt: '2027-01-19T08:00:00Z', allowQuotes: true, allowInvoices: false, rfqs: [], orders: [], submissions: [] }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
let calls: { url: string; path: string; method: string; body: Record<string, unknown>; csrf: string | null }[] = [], reads: Record<string, unknown> = {}, answer: Response | null = null
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; answer = null; sessionStorage.clear()
  reads = { 'finance/budgets': budgets, ['finance/budgets/' + budgetId]: budget, 'finance/invoices': invoices, ['finance/invoices/' + invoiceId]: invoice, 'finance/portal-links': links,
    'finance/choices/suppliers': { schemaVersion: 'finance-choices.v1', items: [{ id: supplierId, label: 'ALPHA · Fictional Alpha', detail: null, vesselId: null, currency: 'EUR' }], total: 1 } }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: person, tenantId: id(99), csrfToken: 'synthetic-only' })
    const path = url.replace(/^.*\/api\/v1\//, '')
    if (init?.method && init.method !== 'GET') { calls.push({ url, path, method: init.method, body: JSON.parse(String(init.body)), csrf: new Headers(init.headers).get('X-CSRF-TOKEN') }); return answer ?? json({ id: id(50), version: 1 }) }
    const found = reads[path.split('?')[0]]; return found ? json(found) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string) => history.replaceState(null, '', '/app/' + path)

describe('NP-13 budgets', () => {
  it('shows an actual it cannot convert as unknown, never as zero', async () => {
    open(`finance-budgets/${budgetId}`); render(<FinanceBudgetWorkspace/>)
    const use = await screen.findByRole('region', { name: 'Use of the budget' })
    const unknown = within(use).getAllByText('Unknown')
    expect(unknown.length).toBeGreaterThan(0)
    expect(unknown.every(x => x.closest('[data-state]')?.getAttribute('data-state') === 'UNKNOWN')).toBe(true)
    expect(use.querySelector('p[data-state="UNKNOWN"]')?.textContent).toMatch(/2 invoices/)
    expect(within(use).queryByText(/^€?0([.,]00)?$/)).toBeNull()
  })
  it('withholds committed spend from a reader without the price right, never shows it as zero', async () => {
    reads['finance/budgets/' + budgetId] = { ...budget, use: { ...budget.use, committed: null, remaining: null, percent: null, committedHidden: true } }
    open(`finance-budgets/${budgetId}`); render(<FinanceBudgetWorkspace/>)
    const use = await screen.findByRole('region', { name: 'Use of the budget' })
    expect(use.querySelectorAll('[data-state="WITHHELD"]').length).toBe(3)
    expect(within(use).queryByText(/300/)).toBeNull()
  })
})

describe('NP-13 invoices', () => {
  it('shows the recorder that another person must approve and never shows an unknown match as matched', async () => {
    open(`finance-invoices/${invoiceId}`); render(<FinanceInvoiceWorkspace/>)
    const note = await screen.findByText(/You recorded this invoice/)
    expect(note.getAttribute('data-state')).toBe('separation-of-duties')
    expect((screen.getByRole('button', { name: 'Approve' }) as HTMLButtonElement).disabled).toBe(true)
    const match = screen.getByRole('region', { name: 'Three-way match' })
    expect(match.querySelector('p[data-state="UNKNOWN"]')).not.toBeNull()
    expect(within(match).queryByText('Matched')).toBeNull()
    expect(within(match).getAllByText('Not configured').length).toBe(2)
  })
  it('withholds the ordered price from a reader without the price right', async () => {
    reads['finance/invoices/' + invoiceId] = { ...invoice, match: { ...invoice.match, pricesHidden: true, lines: invoice.match.lines.map(l => ({ ...l, orderedPrice: null })) } }
    open(`finance-invoices/${invoiceId}`); render(<FinanceInvoiceWorkspace/>)
    const match = await screen.findByRole('region', { name: 'Three-way match' })
    expect(match.querySelectorAll('[data-state="WITHHELD"]').length).toBe(1)
  })
  it('warns on the list that tolerances are not approved', async () => {
    open('finance-invoices'); render(<FinanceInvoiceWorkspace/>)
    expect((await screen.findByText(/Matching tolerances are not approved/)).getAttribute('data-state')).toBe('tolerance-not-configured')
    expect(screen.getByRole('tab', { name: 'Purchase invoices' }).getAttribute('aria-selected')).toBe('true')
  })
})

describe('NP-13 supplier portal links', () => {
  it('shows an issued link once, with the secret in the fragment, and keeps it nowhere', async () => {
    answer = json(issued)
    open('supplier-portal-links/new'); render(<SupplierPortalLinksWorkspace/>)
    const supplier = await screen.findByRole('combobox', { name: /^Supplier/ })
    await waitFor(() => expect(within(supplier).getAllByRole('option').length).toBe(2))
    await userEvent.selectOptions(supplier, supplierId)
    await userEvent.click(screen.getByRole('button', { name: 'Issue a portal link' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ path: 'finance/portal-links', method: 'POST', csrf: 'synthetic-only', body: { supplierId, days: 30, allowQuotes: true, allowInvoices: false, note: null } })
    const address = await screen.findByLabelText('Portal address') as HTMLInputElement
    expect(address.value).toBe(`${window.location.origin}/app/supplier-portal#${token}`)
    expect(screen.getByText(/shown only once/).getAttribute('data-state')).toBe('shown-once')
    expect(JSON.stringify({ ...sessionStorage })).not.toContain(token)
    expect(JSON.stringify({ ...localStorage })).not.toContain(token)
  })
})

describe('NP-13 public supplier portal', () => {
  it('reads the link from the fragment, clears the address bar and sends the secret only in the body', async () => {
    answer = json(view)
    history.replaceState(null, '', '/app/supplier-portal#' + token); render(<SupplierPortalPage/>)
    expect(await screen.findByText('Fictional Alpha')).toBeTruthy()
    expect(window.location.hash).toBe('')
    expect(window.location.href).not.toContain(token)
    expect(calls).toHaveLength(1)
    expect(calls[0]).toMatchObject({ path: 'supplier-portal/view', method: 'POST', body: { token } })
    expect(calls[0].url).not.toContain(token)
  })
  it('shows one neutral message for a link that is not valid', async () => {
    answer = json({ code: 'portal_link_unavailable' }, 409)
    history.replaceState(null, '', '/app/supplier-portal#' + token); render(<SupplierPortalPage/>)
    expect((await screen.findByText(/not valid or has expired/)).getAttribute('data-code')).toBe('portal_link_unavailable')
    expect(sessionStorage.getItem('poseidon.supplier-portal')).toBeNull()
  })
  it('asks for the link when the address has none', async () => {
    history.replaceState(null, '', '/app/supplier-portal'); render(<SupplierPortalPage/>)
    expect(await screen.findByText(/only through the link/)).toBeTruthy()
    expect(calls).toHaveLength(0)
  })
})
