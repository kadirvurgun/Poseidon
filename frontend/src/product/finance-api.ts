import type { components } from '../generated/api'
import { ApiError, request } from './api'

// NP-13: budgets, invoices with payments, finance settings and the supplier portal. POSEIDON is no accounting ledger: amounts stay the decimal text
// the server wrote, beside their currency, and the browser never calculates with them. A figure the server cannot know is null and shown as unknown.
type S = components['schemas']
export type FinanceSettingSet = S['FinanceSettingSetDto']; export type FinanceSettings = S['FinanceSettingsDto']; export type FinanceSettingContent = S['FinanceSettingContent']
export type Budget = S['BudgetDto']; export type Budgets = S['BudgetsDto']; export type BudgetLineInput = S['BudgetLineInput']; export type BudgetUse = S['BudgetUseDto']
export type Invoice = S['InvoiceDto']; export type Invoices = S['InvoicesDto']; export type InvoiceLineInput = S['InvoiceLineInput']; export type Payment = S['PaymentDto']; export type Match = S['MatchDto']
export type FinanceEvent = S['FinanceEventDto']; export type FinanceChoice = S['FinanceChoiceDto']; export type FinanceChoices = S['FinanceChoicesDto']
export type PortalLink = S['PortalLinkDto']; export type PortalLinks = S['PortalLinksDto']; export type PortalSubmission = S['PortalSubmissionDto']; export type PortalSubmissions = S['PortalSubmissionsDto']
export type PortalView = S['PortalViewDto']; export type PortalReceipt = S['PortalReceiptDto']; export type PortalRfq = S['PortalRfqDto']; export type PortalOrder = S['PortalOrderDto']
export type InvoiceKind = 'PURCHASE' | 'SALES'

async function read<T extends { schemaVersion: string }>(path: string, schema: string, signal: AbortSignal): Promise<T> {
  const value = await request<T>(path, signal)
  if (value?.schemaVersion !== schema) throw new ApiError(502, 'invalid_contract')
  return value
}
export const financeApi = {
  settings: (signal: AbortSignal) => read<FinanceSettings>('finance/settings', 'finance-settings.v1', signal),
  budgets: (params: string, signal: AbortSignal) => read<Budgets>('finance/budgets?' + params, 'finance-budgets.v1', signal),
  budget: (id: string, signal: AbortSignal) => request<Budget>('finance/budgets/' + id, signal),
  invoices: (params: string, signal: AbortSignal) => read<Invoices>('finance/invoices?' + params, 'finance-invoices.v1', signal),
  invoice: (id: string, signal: AbortSignal) => request<Invoice>('finance/invoices/' + id, signal),
  choices: (kind: 'suppliers' | 'orders', params: string, signal: AbortSignal) => read<FinanceChoices>(`finance/choices/${kind}${params && '?' + params}`, 'finance-choices.v1', signal),
  links: (params: string, signal: AbortSignal) => read<PortalLinks>('finance/portal-links?' + params, 'supplier-portal-links.v1', signal),
  submissions: (params: string, signal: AbortSignal) => read<PortalSubmissions>('finance/portal-submissions?' + params, 'supplier-portal-submissions.v1', signal),
}
/** The public portal address of a link. The secret travels in the fragment, so it never reaches a server log or a Referer header. */
export const portalPage = '/app/supplier-portal'
export const portalUrl = (origin: string, token: string) => `${origin}${portalPage}#${token}`
