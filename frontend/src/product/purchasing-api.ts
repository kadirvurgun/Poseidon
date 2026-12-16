import type { components } from '../generated/api'
import { ApiError, request } from './api'

// NP-12: supplier master, stock ledger and the way from a requisition to a goods receipt. Quantities and amounts stay the decimal text the server
// wrote; the browser never calculates with them. Every command carries CSRF, an Idempotency-Key kept per payload and the version that was read.
type S = components['schemas']
export type Supplier = S['SupplierDto']; export type Suppliers = S['SuppliersDto']; export type SupplierContent = S['SupplierContent']
export type StockLocation = S['StockLocationDto']; export type StockLocations = S['StockLocationsDto']
export type StockBalance = S['StockBalanceDto']; export type StockBalances = S['StockBalancesDto']; export type StockMovement = S['StockMovementDto']; export type SpareLink = S['SpareStockLinkDto']
export type SupplyItem = S['SupplyItemDto']; export type SupplyVessel = S['OperationVesselDto']; export type SupplyStep = S['SupplyStepDto']; export type PurchaseEvent = S['PurchaseEventDto']
export type Requisition = S['RequisitionDto']; export type Requisitions = S['RequisitionsDto']; export type RequisitionLine = S['RequisitionLineInput']
export type Rfq = S['RfqDto']; export type Rfqs = S['RfqsDto']; export type Offer = S['OfferDto']; export type ExchangeRate = S['ExchangeRateDto']
export type Choice = S['SupplyChoiceDto']; export type ChoiceKind = 'parts' | 'suppliers' | 'locations' | 'requisitions' | 'awards' | 'work-orders' | 'spare-proposals' | 'spares'
export type Order = S['OrderDto']; export type Orders = S['OrdersDto']
export type LimitSet = S['PurchaseLimitSetDto']; export type Limits = S['PurchaseLimitsDto']; export type Limit = S['PurchaseLimit']

async function read<T extends { schemaVersion: string }>(path: string, schema: string, signal: AbortSignal): Promise<T> {
  const value = await request<T>(path, signal)
  if (value?.schemaVersion !== schema) throw new ApiError(502, 'invalid_contract')
  return value
}
const at = (vessel: string | null, extra = '') => vessel === null ? extra && '?' + extra : `?vesselId=${vessel}${extra && '&' + extra}`
// Lists are searched, filtered, sorted and paged by the server; `params` is that query. `frame` asks for one row only: what a form needs around it.
export const frame = 'pageSize=1'
export const supplyApi = {
  suppliers: (params: string, signal: AbortSignal) => read<Suppliers>('purchasing/suppliers?' + params, 'suppliers.v1', signal),
  supplier: (id: string, signal: AbortSignal) => request<Supplier>('purchasing/suppliers/' + id, signal),
  locations: (params: string, signal: AbortSignal) => read<StockLocations>('stock/locations?' + params, 'stock-locations.v1', signal),
  location: (id: string, signal: AbortSignal) => request<StockLocation>('stock/locations/' + id, signal),
  balances: (params: string, signal: AbortSignal) => read<StockBalances>('stock/balances?' + params, 'stock-balances.v1', signal),
  balance: (location: string, item: string, signal: AbortSignal) => request<StockBalance>(`stock/balances/${location}/${item}`, signal),
  movements: (location: string, item: string, page: number, signal: AbortSignal) => read<S['StockMovementsDto']>(`stock/movements?locationId=${location}&itemId=${item}&page=${page}&pageSize=50`, 'stock-movements.v1', signal),
  spareLinks: (vessel: string, item: string, signal: AbortSignal) => read<S['SpareStockLinksDto']>('stock/spare-links' + at(vessel, `itemId=${item}&pageSize=100`), 'spare-stock-links.v1', signal),
  requisitions: (params: string, signal: AbortSignal) => read<Requisitions>('purchasing/requisitions?' + params, 'purchase-requisitions.v1', signal),
  requisition: (id: string, signal: AbortSignal) => request<Requisition>('purchasing/requisitions/' + id, signal),
  rfqs: (params: string, signal: AbortSignal) => read<Rfqs>('purchasing/rfqs?' + params, 'purchase-rfqs.v1', signal),
  rfq: (id: string, signal: AbortSignal) => request<Rfq>('purchasing/rfqs/' + id, signal),
  rates: (currencies: string, page: number, signal: AbortSignal) => read<S['ExchangeRatesDto']>(`purchasing/exchange-rates?currencies=${currencies}&page=${page}`, 'exchange-rates.v1', signal),
  orders: (params: string, signal: AbortSignal) => read<Orders>('purchasing/orders?' + params, 'purchase-orders.v1', signal),
  order: (id: string, signal: AbortSignal) => request<Order>('purchasing/orders/' + id, signal),
  limits: (signal: AbortSignal) => read<Limits>('purchasing/approval-limits', 'purchase-approval-limits.v1', signal),
  choices: (kind: ChoiceKind, params: string, signal: AbortSignal) => read<S['SupplyChoicesDto']>(`purchasing/choices/${kind}${params && '?' + params}`, 'supply-choices.v1', signal),
}
export const supplyPath = (path: string, vessel: string | null) => path + at(vessel)
export const sendSupply = <T,>(method: 'PUT' | 'POST', path: string, body: unknown, csrf: string, key: string, signal: AbortSignal) =>
  request<T>(path, signal, { method, headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body) })
