import { ApiError, request } from './api'
import { isGuid } from './identifiers'
import { calendar, timestamp } from './date-validation'
import { decodeMetricScalar, type MetricScalar } from './metrics-api'

// SCREENS-REPORTS: closed decoders for GET /api/v1/executive-dashboard and /api/v1/reporting/standard-reports.
// The browser computes no metric and no report row; an unexpected shape fails closed instead of rendering as zero.
export type AnalyticsVessel = { id: string; code: string; name: string; kind: 'Ship' | 'Tug' }
export type VesselValue = { vesselId: string; state: MetricScalar['state']; value: string | null; quality: MetricScalar['quality']; unknownCount: number; reasons: string[] }
export type Indicator = { metric: MetricScalar; byVessel: VesselValue[] }
export type ExecutiveDashboard = { asOf: string; vesselId: string | null; vessels: AnalyticsVessel[]; indicators: Indicator[] }
export type StandardReport = { id: string; datasetState: 'ACTIVE' | 'DATASET_NOT_ACTIVE'; columns: string[]; filters: string[]; periodField: string | null
  defaultPeriodDays: number | null; ownerModule: string; source: string }
export type ReportLibrary = { items: StandardReport[]; vessels: AnalyticsVessel[]; canExport: boolean }
export type ReportRow = { vesselId: string | null; sourceId: string; cells: (string | null)[]; withheld: string[] }
export type ReportCoverage = { vessels: number; read: number; notCollected: number; unreadable: number; partial: boolean }
export type ReportResult = { contractVersion: 'standard-reports.v1'; reportId: string; asOf: string; vesselId: string | null; from: string | null; to: string | null
  columns: string[]; rows: ReportRow[]; total: number; offset: number; limit: number; hasMore: boolean; coverage: ReportCoverage; basis: string }
export type ReportFilter = { vessel: string; from: string; to: string; offset: number }

export const reportIdPattern = /^STD-(0[1-9]|10)$/
const object = (x: unknown): x is Record<string, unknown> => !!x && typeof x === 'object' && !Array.isArray(x)
const exact = (x: Record<string, unknown>, keys: string[]) => Object.keys(x).length === keys.length && keys.every(k => Object.hasOwn(x, k))
const count = (x: unknown): x is number => typeof x === 'number' && Number.isSafeInteger(x) && x >= 0
const text = (x: unknown, max = 400): x is string => typeof x === 'string' && x.length > 0 && x.length <= max
const names = (x: unknown): x is string[] => Array.isArray(x) && x.length <= 16 && new Set(x).size === x.length && x.every(c => typeof c === 'string' && /^[a-z][A-Za-z]{1,39}$/.test(c))
const codes = (x: unknown): x is string[] => Array.isArray(x) && x.length <= 16 && x.every(c => typeof c === 'string' && /^[A-Z][A-Z0-9_]{1,63}$/.test(c))
const instant = (x: unknown): x is string => typeof x === 'string' && timestamp(x)
function fail(): never { throw new ApiError(502, 'invalid_analytics_contract') }

export function decodeVessels(x: unknown): AnalyticsVessel[] {
  if (!Array.isArray(x) || x.length > 1000) fail()
  const ids = new Set<string>()
  for (const v of x as unknown[]) {
    if (!object(v) || !exact(v, ['id', 'code', 'name', 'kind']) || !isGuid(v.id) || ids.has(v.id) || !text(v.code) || !text(v.name) || v.kind !== 'Ship' && v.kind !== 'Tug') fail()
    ids.add(v.id)
  }
  return x as AnalyticsVessel[]
}

export function decodeIndicator(row: unknown, known: Set<string>, vesselId?: string): Indicator {
  if (!object(row) || !exact(row, ['metric', 'byVessel']) || !object(row.metric) || !text(row.metric.metricId, 120) || !Array.isArray(row.byVessel)) fail()
  const metric = decodeMetricScalar(row.metric, row.metric.metricId, vesselId), seen = new Set<string>()
  for (const v of row.byVessel as unknown[]) {
    if (!object(v) || !exact(v, ['vesselId', 'state', 'value', 'quality', 'unknownCount', 'reasons']) || typeof v.vesselId !== 'string' || !known.has(v.vesselId) || seen.has(v.vesselId) ||
      !['VALUE', 'SUPPRESSED', 'UNKNOWN', 'UNAVAILABLE'].includes(v.state as string) || !['COMPLETE', 'PARTIAL', 'UNKNOWN'].includes(v.quality as string) ||
      !count(v.unknownCount) || !codes(v.reasons) ||
      (v.state === 'VALUE' ? typeof v.value !== 'string' || !/^(0|[1-9][0-9]{0,17})$/.test(v.value) || v.quality === 'UNKNOWN' : v.value !== null) ||
      v.quality === 'COMPLETE' && (v.state !== 'VALUE' || v.unknownCount > 0)) fail()
    seen.add(v.vesselId)
  }
  return { metric, byVessel: row.byVessel as VesselValue[] }
}

export function decodeExecutiveDashboard(x: unknown, vesselId?: string): ExecutiveDashboard {
  if (!object(x) || !exact(x, ['contractVersion', 'asOf', 'vesselId', 'vessels', 'indicators']) || x.contractVersion !== 'executive-dashboard.v1' || !instant(x.asOf) ||
    x.vesselId !== (vesselId ?? null) || !Array.isArray(x.indicators) || x.indicators.length > 32) fail()
  const vessels = decodeVessels(x.vessels), known = new Set(vessels.map(v => v.id))
  if (vesselId && vessels.some(v => v.id !== vesselId)) fail()
  const indicators = (x.indicators as unknown[]).map(row => decodeIndicator(row, known, vesselId))
  if (new Set(indicators.map(i => i.metric.metricId)).size !== indicators.length) fail()
  return { asOf: x.asOf, vesselId: vesselId ?? null, vessels, indicators }
}

export function decodeReportLibrary(x: unknown): ReportLibrary {
  if (!object(x) || !exact(x, ['contractVersion', 'items', 'vessels', 'canExport']) || x.contractVersion !== 'standard-reports.v1' || typeof x.canExport !== 'boolean' ||
    !Array.isArray(x.items) || x.items.length > 32) fail()
  const ids = new Set<string>()
  for (const r of x.items as unknown[]) {
    if (!object(r) || !exact(r, ['id', 'datasetState', 'columns', 'filters', 'periodField', 'defaultPeriodDays', 'ownerModule', 'source']) ||
      typeof r.id !== 'string' || !reportIdPattern.test(r.id) || ids.has(r.id) || !names(r.columns) || !names(r.filters) || !text(r.ownerModule) || !text(r.source) ||
      !(r.periodField === null || typeof r.periodField === 'string' && r.columns.includes(r.periodField)) ||
      !(r.defaultPeriodDays === null || count(r.defaultPeriodDays) && r.defaultPeriodDays <= 366) ||
      // A template without a dataset carries no columns: it can never look like an empty, successful report.
      (r.datasetState === 'ACTIVE' ? r.columns.length === 0 : r.datasetState !== 'DATASET_NOT_ACTIVE' || r.columns.length !== 0)) fail()
    ids.add(r.id)
  }
  return { items: x.items as StandardReport[], vessels: decodeVessels(x.vessels), canExport: x.canExport }
}

function decodeRow(r: unknown, columns: string[]) {
  // NP-10: a row of no vessel (office training item, company management review) carries vesselId null.
  if (!object(r) || !exact(r, ['vesselId', 'sourceId', 'cells', 'withheld']) || !(r.vesselId === null || isGuid(r.vesselId)) || !isGuid(r.sourceId) || !Array.isArray(r.cells) || !names(r.withheld)) fail()
  const cells = r.cells as unknown[]
  // A withheld column never carries a value.
  if (cells.length !== columns.length || !cells.every(cell => cell === null || typeof cell === 'string') ||
    !r.withheld.every(w => columns.includes(w) && cells[columns.indexOf(w)] === null)) fail()
}

export function decodeReportResult(x: unknown, id: string, filter: ReportFilter): ReportResult {
  if (!object(x) || !exact(x, ['contractVersion', 'reportId', 'asOf', 'vesselId', 'from', 'to', 'columns', 'rows', 'total', 'offset', 'limit', 'hasMore', 'coverage', 'basis']) ||
    x.contractVersion !== 'standard-reports.v1' || x.reportId !== id || !instant(x.asOf) || x.vesselId !== (filter.vessel || null) ||
    x.from !== (filter.from || null) || x.to !== (filter.to || null) || !names(x.columns) || x.columns.length === 0 || !Array.isArray(x.rows) ||
    !count(x.total) || x.offset !== filter.offset || !count(x.limit) || x.rows.length > x.limit || !text(x.basis, 64) ||
    x.hasMore !== (filter.offset + x.rows.length < x.total) || !object(x.coverage)) fail()
  const c = x.coverage, columns = x.columns
  if (!exact(c, ['vessels', 'read', 'notCollected', 'unreadable', 'partial']) || !count(c.vessels) || !count(c.read) || !count(c.notCollected) || !count(c.unreadable) ||
    typeof c.partial !== 'boolean' || c.read + c.notCollected + c.unreadable !== c.vessels) fail()
  for (const row of x.rows as unknown[]) decodeRow(row, columns)
  return x as unknown as ReportResult
}

// Closed URL state of the report run page; a malformed vessel, period or offset is refused, never silently widened.
// RPT-01: the library and the dashboard catalog are grids; their search, sort, page and column filters stay in the address.
const gridKey = (k: string) => ['q', 'sort', 'dir', 'page', 'pageSize'].includes(k) || k.startsWith('f.')
export type ReportLibraryView = 'library' | 'dashboards'
export function readReportRoute(href: string): { id: string | null; view: ReportLibraryView; filter: ReportFilter; invalid: boolean } {
  const url = new URL(href, window.location.origin), p = url.searchParams, value = (k: string) => p.get(k) ?? ''
  const match = /^\/app\/analytics-reports(?:\/(std-(?:0[1-9]|10)))?\/?$/.exec(url.pathname), offset = value('offset'), keys = [...p.keys()]
  const view: ReportLibraryView = !match?.[1] && value('view') === 'dashboards' ? 'dashboards' : 'library'
  const invalid = !match || keys.some(k => p.getAll(k).length !== 1) ||
    (match[1] ? keys.some(k => !['vessel', 'from', 'to', 'offset'].includes(k)) : keys.some(k => k === 'view' ? value(k) !== 'dashboards' : !gridKey(k))) ||
    value('vessel') !== '' && !isGuid(value('vessel')) || ['from', 'to'].some(k => value(k) !== '' && !calendar(value(k))) ||
    value('from') !== '' && value('to') !== '' && value('from') > value('to') || offset !== '' && !/^(0|[1-9][0-9]{0,3}|10000)$/.test(offset)
  return { id: match?.[1]?.toUpperCase() ?? null, view, invalid, filter: invalid ? { vessel: '', from: '', to: '', offset: 0 } :
    { vessel: value('vessel').toLowerCase(), from: value('from'), to: value('to'), offset: Number(offset || 0) } }
}
const params = (filter: Partial<ReportFilter>, vesselKey: 'vessel' | 'vesselId') => {
  const p = new URLSearchParams()
  if (filter.vessel) p.set(vesselKey, filter.vessel)
  if (filter.from) p.set('from', filter.from)
  if (filter.to) p.set('to', filter.to)
  if (filter.offset) p.set('offset', String(filter.offset))
  const query = p.toString()
  return query ? '?' + query : ''
}
export const reportHref = (id: string, filter: Partial<ReportFilter> = {}) => `/app/analytics-reports/${id.toLowerCase()}${params(filter, 'vessel')}`
// 55.01 paragraph:1184: the certificate report opens with today plus the upcoming period (UTC calendar, like the server).
export function defaultPeriod(report: StandardReport, now = new Date()): Partial<ReportFilter> {
  if (report.defaultPeriodDays === null) return {}
  return { from: now.toISOString().slice(0, 10), to: new Date(now.getTime() + report.defaultPeriodDays * 86_400_000).toISOString().slice(0, 10) }
}

const reports = 'reporting/standard-reports'
export const analyticsApi = {
  dashboard: async (signal: AbortSignal, vesselId?: string) =>
    decodeExecutiveDashboard(await request<unknown>(`executive-dashboard${vesselId ? `?vesselId=${encodeURIComponent(vesselId)}` : ''}`, signal), vesselId),
  library: async (signal: AbortSignal) => decodeReportLibrary(await request<unknown>(reports, signal)),
  run: async (id: string, filter: ReportFilter, signal: AbortSignal) => decodeReportResult(await request<unknown>(`${reports}/${id}${params(filter, 'vesselId')}`, signal), id, filter),
  async download(id: string, filter: ReportFilter, signal: AbortSignal): Promise<Blob> {
    const response = await fetch(`/api/v1/${reports}/${id}/export${params({ ...filter, offset: 0 }, 'vesselId')}`, { signal, credentials: 'same-origin', cache: 'no-store' })
    if (!response.ok) {
      let code: string | undefined
      try { code = ((await response.json()) as { code?: string }).code } catch { /* Proxy errors need not be JSON. */ }
      throw new ApiError(response.status, code)
    }
    if (!(response.headers.get('Content-Type') ?? '').startsWith('text/csv')) throw new ApiError(502, 'invalid_analytics_contract')
    return response.blob()
  },
}
