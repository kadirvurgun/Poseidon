import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { changeAppLanguage } from '../i18n'
import { PayrollAllotmentsWorkspace, PayrollExpensesWorkspace, PayrollWorkspace } from './PayrollWorkspace'
import { MyPayroll } from './PayrollSelfSection'
import { WageScalesWorkspace } from './WageScalesWorkspace'
import type { Allotment, Allotments, ExpenseClaim, ExpenseClaims, PayrollStatement, PayrollStatements, SelfPayroll, WageScale, WageScales } from './payroll-api'

// NP-14: payroll pages against a mocked API. Synthetic ids and fictional names only.
const id = (n: number) => `00000000-0000-4000-8000-${String(n).padStart(12, '0')}`
const ship = id(1), statementId = id(2), person = id(3), scaleId = id(4), allotmentId = id(5), actor = id(7)
const at = '2026-12-20T08:00:00Z'
const vessels = [{ id: ship, code: 'SYN-1', name: 'Fictional One', kind: 'Ship', canWrite: true, status: 'Active' }]
const label = { id: person, displayName: 'Fictional Seafarer', nameState: 'Visible' }
const unknownStatement: PayrollStatement = { id: statementId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', personId: person, person: label, year: 2026, month: 11, currency: null, scaleId: null,
  daysOnBoard: null, daysInMonth: 30, gross: null, earnings: null, deductions: null, reimbursed: null, net: null, unknown: ['scale_not_approved', 'no_contract_in_period', 'period_not_ended'], notes: null, state: 'DRAFT', lines: [],
  revision: 1, version: 3, createdBy: actor, approvedBy: null, approvedAt: null, savedAt: at, canEdit: true,
  steps: [{ action: 'SUBMIT', refusal: 'statement_unknown' }, { action: 'WITHDRAW', refusal: 'reason_required' }], history: [] }
const known: PayrollStatement = { ...unknownStatement, daysOnBoard: 30, currency: 'USD', scaleId, gross: '1200.00', earnings: '1350.00', deductions: '410.00', reimbursed: '22.00', net: '962.00', unknown: [], state: 'APPROVED', canEdit: false,
  lines: [{ lineNo: 1, kind: 'BASIC', source: 'SCALE', description: 'AB', amount: '1200.00', original: '1200', originalCurrency: 'USD', rateId: null, rate: null, rateOn: null, rateSource: null, contractId: id(9), days: 30, expenseClaimId: null, allotmentId: null },
    { lineNo: 2, kind: 'ADVANCE', source: 'MANUAL', description: 'Fictional cash advance', amount: '110.00', original: '100', originalCurrency: 'EUR', rateId: id(10), rate: '1.1', rateOn: '2026-11-28', rateSource: 'FICTIONAL bank', contractId: null, days: null, expenseClaimId: null, allotmentId: null }], steps: [] }
const claimId = id(6)
const claim: ExpenseClaim = { id: claimId, vesselId: ship, vesselCode: 'SYN-1', vesselName: 'Fictional One', personId: person, person: label, spentOn: '2026-11-03', category: 'MEDICAL', description: 'Fictional clinic visit', amount: '40', currency: 'USD',
  receiptFileIds: [id(11)], state: 'DRAFT', settledStatementId: null, revision: 1, version: 4, createdBy: actor, approvedBy: null, approvedAt: null, savedAt: at, canEdit: true, steps: [], history: [] }
const claims: ExpenseClaims = { schemaVersion: 'payroll-expenses.v1', items: [claim], total: 1, page: 1, pageSize: 25, categories: [], currencies: ['USD'], vessels, coverage: [] }
const statements: PayrollStatements = { schemaVersion: 'payroll-statements.v1', items: [unknownStatement], total: 1, page: 1, pageSize: 25, kinds: [], currencies: ['USD', 'EUR'], vessels, coverage: [] }
const scale: WageScale = { id: scaleId, seriesId: scaleId, versionNo: 1, vesselId: null, vesselCode: null, vesselName: null, title: 'FICTIONAL company wage scale - draft', currency: 'USD', proRataBasis: null, notes: null, state: 'DRAFT',
  provenance: 'SyntheticUnverified', lines: [{ lineNo: 1, rank: 'KURGUSAL-MASTER', component: 'BASIC', monthlyAmount: '1000' }], missing: ['pro_rata_basis'], revision: 1, version: 1, createdBy: actor, approvedBy: null, approvedAt: null, savedAt: at,
  canEdit: true, canRevise: false, steps: [{ action: 'SUBMIT', refusal: 'scale_synthetic' }], history: [] }
const scales: WageScales = { schemaVersion: 'payroll-scales.v1', items: [scale], total: 1, page: 1, pageSize: 25, currencies: ['USD'], components: [], bases: ['CALENDAR_DAYS', 'THIRTY_DAYS'], ranks: [], vessels, canWriteShore: true, showsShore: true, coverage: [] }
const allotment: Allotment = { id: allotmentId, personId: person, person: label, beneficiary: 'Fictional Beneficiary', relationship: 'SPOUSE', payeeReference: 'FICTIONAL-REF', amount: '300', currency: 'USD', validFrom: '2026-12-01', validTo: null,
  state: 'REQUESTED', requestedAt: at, decidedBy: null, decidedAt: null, decisionReason: null, endedAt: null, revision: 1, version: 2, confirmRefusal: null, declineRefusal: 'reason_required', canEnd: false }
const allotments: Allotments = { schemaVersion: 'payroll-allotments.v1', items: [allotment], total: 1, page: 1, pageSize: 25 }
const mine: SelfPayroll = { schemaVersion: 'my-payroll.v1', linkState: 'LINKED', statements: [known], allotments: [{ ...allotment, state: 'ACTIVE', canEnd: true, confirmRefusal: 'permission_denied', declineRefusal: 'permission_denied' }], expenses: [], currencies: ['USD'] }

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } })
let calls: { path: string; method: string; body: Record<string, unknown> }[] = [], reads: Record<string, unknown> = {}
beforeEach(async () => {
  await changeAppLanguage('en', false)
  calls = []; sessionStorage.clear()
  reads = { 'payroll/statements': statements, ['payroll/statements/' + statementId]: unknownStatement, 'payroll/scales': scales, ['payroll/scales/' + scaleId]: scale, 'payroll/allotments': allotments, 'me/payroll': mine,
    'payroll/expenses': claims, ['payroll/expenses/' + claimId]: claim, 'payroll/persons': { schemaVersion: 'payroll-persons.v1', items: [{ personId: person, person: label, rank: 'AB' }] } }
  vi.stubGlobal('fetch', vi.fn(async (url: string, init?: RequestInit) => {
    if (url.endsWith('auth/session')) return json({ authenticated: true, canRead: true, canReadCompanies: true, canCreate: true, canSearch: false, actorId: actor, tenantId: id(99), csrfToken: 'synthetic-only' })
    const path = url.replace(/^.*\/api\/v1\//, '')
    if (init?.method && init.method !== 'GET') { calls.push({ path, method: init.method, body: JSON.parse(String(init.body)) }); return json({ id: id(50), version: 1 }) }
    const found = reads[path.split('?')[0]]; return found ? json(found) : json({ code: 'resource_not_found' }, 404)
  }))
})
afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); history.replaceState(null, '', '/') })
const open = (path: string) => history.replaceState(null, '', '/app/' + path)

describe('NP-14 monthly pay accounts', () => {
  it('shows unknown amounts with their reasons, never as zero, and keeps submission refused', async () => {
    open(`payroll/${statementId}`); render(<PayrollWorkspace/>)
    expect(await screen.findByText('Not known yet.')).toBeTruthy()
    expect(screen.getByText('No approved wage scale for this vessel or the company.')).toBeTruthy()
    expect(screen.getByText('No approved employment contract covers this month.')).toBeTruthy()
    const totals = screen.getByRole('region', { name: 'Monthly account' })
    // QA NP-14: the days on board are unknown too (the month has not ended), never 0 of 30.
    expect(within(totals).getAllByText('Unknown').length).toBeGreaterThanOrEqual(6)
    expect(within(totals).queryByText(/^0([.,]00)?\s/)).toBeNull(); expect(within(totals).queryByText(/of 30 days/)).toBeNull()
    expect(screen.getByText(/The month has not ended while the seafarer is on board/)).toBeTruthy()
    expect((screen.getByRole('button', { name: 'Send for approval' }) as HTMLButtonElement).disabled).toBe(true)
    expect(screen.getByText(/calculates no tax and no social security/)).toBeTruthy()
  })
  it('lists the statements with an unknown net as unknown', async () => {
    open('payroll'); render(<PayrollWorkspace/>)
    const grid = await within(await screen.findByRole('main')).findByRole('table')
    expect((await within(grid).findAllByText('Fictional Seafarer')).length).toBeGreaterThan(0)
    expect(within(grid).getAllByText('Unknown').length).toBeGreaterThan(0)
  })
})

describe('NP-14 crew expense receipts', () => {
  it('asks for a saved draft before a receipt is added to a new claim', async () => {
    open(`payroll-expenses/new?vessel=${ship}`); render(<PayrollExpensesWorkspace/>)
    expect(await screen.findByTestId('receipt-save-first')).toBeTruthy()
    expect(document.querySelector('input[type="file"]')).toBeNull()
  })
  it('uploads a receipt of a saved draft through the claim\'s own private receipt route', async () => {
    open(`payroll-expenses/${claimId}/edit`); render(<PayrollExpensesWorkspace/>)
    await screen.findByText('Add a receipt', { exact: false })
    expect(screen.queryByTestId('receipt-save-first')).toBeNull()
    const input = document.querySelector('input[type="file"]') as HTMLInputElement
    const chosen = new File([new Uint8Array([1, 2, 3])], 'clinic invoice.png', { type: 'image/png' })
    Object.defineProperty(chosen, 'arrayBuffer', { value: async () => new Uint8Array([1, 2, 3]).buffer }) // jsdom has no File.arrayBuffer
    vi.spyOn(crypto.subtle, 'digest').mockResolvedValue(new Uint8Array(32).buffer) // jsdom buffers belong to another realm
    await userEvent.upload(input, chosen)
    await waitFor(() => expect(calls.length).toBeGreaterThanOrEqual(1))
    expect(calls[0].path).toBe(`vessels/${ship}/payroll-expenses/${claimId}/receipts`)
    // The original (possibly medical) file name never leaves the browser.
    expect(calls[0].body).toMatchObject({ name: 'receipt.png', mime: 'image/png' })
  })
  // UAT QA-056 (29.12.2026): a .txt receipt was sent, refused with 400 and shown as "could not be uploaded, try again".
  it('names the accepted receipt types for another file and sends nothing', async () => {
    open(`payroll-expenses/${claimId}/edit`); render(<PayrollExpensesWorkspace/>)
    await screen.findByText('Add a receipt', { exact: false })
    const input = document.querySelector('input[type="file"]') as HTMLInputElement
    expect(input).toHaveAttribute('accept', 'image/png,image/jpeg,application/pdf')
    fireEvent.change(input, { target: { files: [new File(['x'], 'note.txt', { type: 'text/plain' })] } })
    expect(await screen.findByTestId('receipt-upload-error')).toHaveTextContent('Upload only PNG, JPEG or PDF.')
    expect(calls).toHaveLength(0)
  })
  it('offers "Add a receipt" on the claim itself and opens its form', async () => {
    open(`payroll-expenses/${claimId}`); render(<PayrollExpensesWorkspace/>)
    await userEvent.setup().click(await screen.findByTestId('receipt-add'))
    expect(location.pathname).toBe(`/app/payroll-expenses/${claimId}/edit`)
  })
})

describe('NP-14 wage scales', () => {
  it('says the fictional demo scale must be saved as own figures and what is still missing', async () => {
    open(`wage-scales/${scaleId}`); render(<WageScalesWorkspace/>)
    expect(await screen.findByText(/FICTIONAL demo scale/)).toBeTruthy()
    expect(screen.getByText(/Still missing: part-month basis/)).toBeTruthy()
    expect(screen.getByText('Company (all vessels)')).toBeTruthy()
  })
})

describe('NP-14 allotments', () => {
  it('confirms a request with the expected version', async () => {
    open('payroll-allotments'); render(<PayrollAllotmentsWorkspace/>)
    const grid = await within(await screen.findByRole('main')).findByRole('table')
    await userEvent.dblClick((await within(grid).findAllByText('Fictional Beneficiary'))[0])
    await userEvent.click(await screen.findByRole('button', { name: 'Confirm' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ path: `payroll/allotments/${allotmentId}/decision`, method: 'POST', body: { expectedVersion: 2, decision: 'CONFIRM', reason: null } })
  })
})

describe('NP-14 own pay in My profile', () => {
  it('shows the approved account with the exchange rate used and lets the seafarer end an allotment', async () => {
    render(<MyPayroll session={{ authenticated: true, csrfToken: 'synthetic-only' } as never}/>)
    const pay = await screen.findByTestId('my-payroll')
    expect(within(pay).getByText(/1\.1 \(2026-11-28, FICTIONAL bank\)/)).toBeTruthy()
    expect(within(pay).getByText('Exchange rate used')).toBeTruthy()
    await userEvent.click(within(pay).getByRole('button', { name: 'End' }))
    await waitFor(() => expect(calls).toHaveLength(1))
    expect(calls[0]).toMatchObject({ path: `me/allotments/${allotmentId}/end`, method: 'POST', body: { expectedVersion: 2 } })
  })
})
