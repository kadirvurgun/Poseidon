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
export type Order = S['OrderDto']; export type Orders = S['OrdersDto']
export type LimitSet = S['PurchaseLimitSetDto']; export type Limits = S['PurchaseLimitsDto']; export type Limit = S['PurchaseLimit']

async function read<T extends { schemaVersion: string }>(path: string, schema: string, signal: AbortSignal): Promise<T> {
  const value = await request<T>(path, signal)
  if (value?.schemaVersion !== schema) throw new ApiError(502, 'invalid_contract')
  return value
}
const at = (vessel: string | null, extra = '') => vessel === null ? extra && '?' + extra : `?vesselId=${vessel}${extra && '&' + extra}`
export const supplyApi = {
  suppliers: (signal: AbortSignal) => read<Suppliers>('purchasing/suppliers', 'suppliers.v1', signal),
  locations: (signal: AbortSignal) => read<StockLocations>('stock/locations', 'stock-locations.v1', signal),
  balances: (signal: AbortSignal) => read<StockBalances>('stock/balances', 'stock-balances.v1', signal),
  movements: (location: string, item: string, signal: AbortSignal) => read<S['StockMovementsDto']>(`stock/movements?locationId=${location}&itemId=${item}`, 'stock-movements.v1', signal),
  spareLinks: (vessel: string, signal: AbortSignal) => read<S['SpareStockLinksDto']>('stock/spare-links' + at(vessel), 'spare-stock-links.v1', signal),
  requisitions: (signal: AbortSignal) => read<Requisitions>('purchasing/requisitions', 'purchase-requisitions.v1', signal),
  requisition: (id: string, signal: AbortSignal) => request<Requisition>('purchasing/requisitions/' + id, signal),
  rfqs: (signal: AbortSignal) => read<Rfqs>('purchasing/rfqs', 'purchase-rfqs.v1', signal),
  rfq: (id: string, signal: AbortSignal) => request<Rfq>('purchasing/rfqs/' + id, signal),
  orders: (signal: AbortSignal) => read<Orders>('purchasing/orders', 'purchase-orders.v1', signal),
  order: (id: string, signal: AbortSignal) => request<Order>('purchasing/orders/' + id, signal),
  limits: (signal: AbortSignal) => read<Limits>('purchasing/approval-limits', 'purchase-approval-limits.v1', signal),
}
export const supplyPath = (path: string, vessel: string | null) => path + at(vessel)
export const sendSupply = <T,>(method: 'PUT' | 'POST', path: string, body: unknown, csrf: string, key: string, signal: AbortSignal) =>
  request<T>(path, signal, { method, headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf, 'Idempotency-Key': key }, body: JSON.stringify(body) })
