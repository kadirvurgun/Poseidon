import type { components } from '../generated/api'
import { ApiError, request } from './api'

// NP-14: wage scales, monthly pay accounts (MLC 2006 Std A2.2.2), crew expense claims and allotments. Amounts stay the decimal text the server
// wrote, beside their currency; the browser never calculates with them. A figure the server cannot know is null with its reasons, never zero.
type S = components['schemas']
export type WageScale = S['WageScaleDto']; export type WageScales = S['WageScalesDto']; export type WageScaleLineInput = S['WageScaleLineInput']
export type PayrollStatement = S['PayrollStatementDto']; export type PayrollStatements = S['PayrollStatementsDto']; export type PayrollLine = S['PayrollLineDto']; export type PayrollLineInput = S['PayrollLineInput']
export type ExpenseClaim = S['ExpenseClaimDto']; export type ExpenseClaims = S['ExpenseClaimsDto']
export type Allotment = S['AllotmentDto']; export type Allotments = S['AllotmentsDto']; export type PayrollChoices = S['PayrollChoicesDto']; export type SelfPayroll = S['SelfPayrollDto']
export type PayrollEvent = S['PayrollEventDto']

async function read<T extends { schemaVersion: string }>(path: string, schema: string, signal: AbortSignal): Promise<T> {
  const value = await request<T>(path, signal)
  if (value?.schemaVersion !== schema) throw new ApiError(502, 'invalid_contract')
  return value
}
export const payrollApi = {
  scales: (params: string, signal: AbortSignal) => read<WageScales>('payroll/scales?' + params, 'payroll-scales.v1', signal),
  scale: (id: string, signal: AbortSignal) => request<WageScale>('payroll/scales/' + id, signal),
  statements: (params: string, signal: AbortSignal) => read<PayrollStatements>('payroll/statements?' + params, 'payroll-statements.v1', signal),
  statement: (id: string, signal: AbortSignal) => request<PayrollStatement>('payroll/statements/' + id, signal),
  persons: (vessel: string, signal: AbortSignal) => read<PayrollChoices>('payroll/persons?vesselId=' + encodeURIComponent(vessel), 'payroll-persons.v1', signal),
  expenses: (params: string, signal: AbortSignal) => read<ExpenseClaims>('payroll/expenses?' + params, 'payroll-expenses.v1', signal),
  expense: (id: string, signal: AbortSignal) => request<ExpenseClaim>('payroll/expenses/' + id, signal),
  allotments: (params: string, signal: AbortSignal) => read<Allotments>('payroll/allotments?' + params, 'payroll-allotments.v1', signal),
  mine: (signal: AbortSignal) => read<SelfPayroll>('me/payroll', 'my-payroll.v1', signal),
}
export const scaleComponents = ['BASIC', 'FIXED_OVERTIME', 'LEAVE_PAY', 'SUBSISTENCE', 'OTHER_FIXED'] as const
export const manualKinds = ['OVERTIME', 'ALLOWANCE', 'BONUS', 'OTHER_EARNING', 'ADVANCE', 'DEDUCTION'] as const
export const expenseCategories = ['TRAVEL', 'MEDICAL', 'ACCOMMODATION', 'MEALS', 'COMMUNICATION', 'TRAINING', 'OTHER'] as const
