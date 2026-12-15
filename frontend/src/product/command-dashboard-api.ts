import { ApiError, request } from './api'
import { decodeIndicator, decodeVessels, type AnalyticsVessel, type Indicator } from './analytics-api'
import { ruleRef, type RuleRef } from './company-rule-api'
import { calendar, timestamp } from './date-validation'
import { isGuid } from './identifiers'
import { isRecordScreen, readRecordRoute, type RecordRoute } from './operation-record-route'
import { lensHref, lensLabels, reviewKeys } from './workspace-lens-api'

// SCREENS-COMMAND: closed decoder for GET /api/v1/command-dashboards/{screen}. The server filters sections and rows; the
// browser adds no row, count, rank or status. A shape that could look like a false "nothing open" fails closed.
export const commandScopes = {
  'command-center': 'VESSEL_OPTIONAL', 'production-home': 'VESSEL_REQUIRED', 'command-bridge': 'VESSEL_REQUIRED', 'fleet-dashboard': 'VESSEL_OPTIONAL',
  'vessel-dashboard': 'VESSEL_REQUIRED', 'master-dashboard': 'VESSEL_REQUIRED', 'dpa-dashboard': 'VESSEL_OPTIONAL', 'chief-engineer-dashboard': 'VESSEL_REQUIRED',
  'chief-officer-dashboard': 'VESSEL_REQUIRED', 'crew-dashboard': 'SELF', 'auditor-dashboard': 'VESSEL_OPTIONAL', 'admin-dashboard': 'TENANT',
  'my-vessel': 'VESSEL_REQUIRED', 'tug-workspace': 'VESSEL_OPTIONAL', 'operations-workspace': 'VESSEL_OPTIONAL', 'ship-operations': 'VESSEL_REQUIRED',
  'vessel-type-hub': 'VESSEL_OPTIONAL', 'tanker-workspace': 'VESSEL_OPTIONAL', 'oil-tanker-workspace': 'VESSEL_OPTIONAL', 'chemical-tanker-workspace': 'VESSEL_OPTIONAL',
  'gas-tanker-workspace': 'VESSEL_OPTIONAL', 'bulk-workspace': 'VESSEL_OPTIONAL', 'container-workspace': 'VESSEL_OPTIONAL', 'special-ship-profile': 'VESSEL_OPTIONAL',
  'voyage-live': 'VESSEL_REQUIRED', 'arrival-readiness': 'VESSEL_REQUIRED', 'environmental-ops': 'VESSEL_REQUIRED', 'colreg-navigation': 'VESSEL_REQUIRED',
  'watch-handover': 'VESSEL_REQUIRED',
  'controlled-knowledge': 'VESSEL_OPTIONAL', 'evidence-quality': 'VESSEL_REQUIRED', 'integration-hub': 'VESSEL_OPTIONAL', 'integration-events': 'VESSEL_OPTIONAL', 'decision-center': 'VESSEL_OPTIONAL', 'mobile-operations': 'SELF', 'mobile-task-center': 'SELF', 'seafarer-welfare': 'VESSEL_REQUIRED', 'pilot-mode': 'TENANT', 'production-readiness': 'TENANT', 'cyber-incident': 'VESSEL_OPTIONAL',
  'cargo-applicability': 'VESSEL_REQUIRED', 'imdg-control': 'VESSEL_REQUIRED', 'bulk-cargo-readiness': 'VESSEL_REQUIRED', 'dangerous-goods-response': 'VESSEL_REQUIRED',
  'cyber-control': 'VESSEL_REQUIRED', 'cyber-readiness': 'VESSEL_REQUIRED', 'cyber-readiness-dashboard': 'VESSEL_OPTIONAL',
  'psc-readiness-2026': 'VESSEL_REQUIRED', 'statutory-readiness': 'VESSEL_REQUIRED', 'cert-document-register': 'VESSEL_OPTIONAL', 'inspection-memory': 'VESSEL_OPTIONAL', 'assurance-review': 'VESSEL_OPTIONAL', 'auditor-mode': 'VESSEL_REQUIRED', 'ism-certification': 'VESSEL_OPTIONAL', 'mlc-certification': 'VESSEL_OPTIONAL', 'isps-security': 'VESSEL_OPTIONAL', 'bwm-compliance': 'VESSEL_REQUIRED', 'loadline-control': 'VESSEL_REQUIRED', 'environmental-records': 'VESSEL_REQUIRED',
  'safety-digital-twin': 'VESSEL_REQUIRED', 'regulatory-ai-governance': 'VESSEL_OPTIONAL', 'safety-culture-pulse': 'TENANT', 'customer-value': 'TENANT', 'poseidon-copilot': 'VESSEL_OPTIONAL',
} as const
export type CommandScreenId = keyof typeof commandScopes
export const sectionGroups = ['FLEET', 'OPERATIONS', 'TECHNICAL', 'CREW', 'ASSURANCE', 'OWN', 'ADMINISTRATION'] as const
export type CommandRow = { section: string; kind: string; sourceId: string; vesselId: string | null; reference: string | null; title: string | null; state: string; severity: string | null
  dueDate: string | null; at: string | null; reasons: string[]; href: string | null; facts: { key: string; value: string }[] }
export type CommandSection = { key: string; group: typeof sectionGroups[number]; kind: 'RECORD' | 'TASK' | 'EXCEPTION'
  state: 'AVAILABLE' | 'NOT_COLLECTED' | 'NOT_CONFIGURED' | 'UNAVAILABLE' | 'VESSEL_REQUIRED'; reason: string | null; readVessels: number; expectedVessels: number; total: number | null; partial: boolean; rows: CommandRow[]
  // How many entries of an approved company list have a usable record. Null: this section has no such list.
  coverage: { covered: number; required: number; rule: RuleRef } | null }
export const contextKeys = ['company', 'imo', 'flag', 'shipType', 'classSociety', 'classNumber', 'gt', 'nt', 'dwt', 'loa', 'breadth', 'draft', 'buildDate', 'mainPropulsionKw', 'tradingArea', 'cargoContext'] as const
export type CommandFact = { key: typeof contextKeys[number]; state: 'RECORDED' | 'NOT_RECORDED' | 'WITHHELD' | 'UNREADABLE'; value: string | null }
export type CommandLink = { key: string; href: string }
export type CommandDashboard = { screenId: CommandScreenId; asOf: string; vesselId: string | null; vessels: AnalyticsVessel[]; context: CommandFact[]; openTasks: { value: number | null; partial: boolean }
  indicators: Indicator[]; sections: CommandSection[]; queue: CommandRow[]; links: CommandLink[]; canSearch: boolean }

const object = (x: unknown): x is Record<string, unknown> => !!x && typeof x === 'object' && !Array.isArray(x)
const exact = (x: Record<string, unknown>, keys: string[]) => Object.keys(x).length === keys.length && keys.every(k => Object.hasOwn(x, k))
const count = (x: unknown): x is number => typeof x === 'number' && Number.isSafeInteger(x) && x >= 0
const text = (x: unknown, max = 4000): x is string => typeof x === 'string' && x.length > 0 && x.length <= max
const optional = (x: unknown) => x === null || typeof x === 'string' && x.length <= 4000
const code = (x: unknown): x is string => typeof x === 'string' && /^[A-Z][A-Z0-9_]{1,63}$/.test(x)
const key = (x: unknown): x is string => typeof x === 'string' && /^[a-z][a-z_]{1,63}$/.test(x)
// Own application path only: no scheme, host, backslash, control character or encoded separator.
const internal = (x: unknown) => typeof x === 'string' && x.length <= 300 && /^\/app\/[a-z0-9-]+(?:\/[0-9a-fA-F-]{36})?(?:\?[a-z]+=[A-Za-z0-9-]+(?:&[a-z]+=[A-Za-z0-9-]+)*)?$/.test(x)
function fail(): never { throw new ApiError(502, 'invalid_command_dashboard_contract') }

const rowKeys = ['section', 'kind', 'sourceId', 'vesselId', 'reference', 'title', 'state', 'severity', 'dueDate', 'at', 'reasons', 'href', 'facts']
function decodeRow(r: unknown, vessels: Set<string>): CommandRow {
  if (!object(r) || !exact(r, rowKeys) || !key(r.section) || typeof r.kind !== 'string' || !/^[A-Z][A-Za-z]{2,63}$/.test(r.kind) || !isGuid(r.sourceId) ||
    !(r.vesselId === null || typeof r.vesselId === 'string' && vessels.has(r.vesselId)) || !optional(r.reference) || !optional(r.title) || !code(r.state) || !(r.severity === null || code(r.severity)) ||
    !(r.dueDate === null || calendar(r.dueDate)) || !(r.at === null || timestamp(r.at)) || !Array.isArray(r.reasons) || r.reasons.length > 32 || !r.reasons.every(code) || !(r.href === null || internal(r.href)) ||
    !Array.isArray(r.facts) || r.facts.length > 12 || !r.facts.every(f => object(f) && exact(f, ['key', 'value']) && key(f.key) && text(f.value, 500)) || new Set(r.facts.map(f => f.key)).size !== r.facts.length) fail()
  return r as CommandRow
}

function decodeSection(s: unknown, vessels: Set<string>): CommandSection {
  if (!object(s) || !exact(s, ['key', 'group', 'kind', 'state', 'reason', 'readVessels', 'expectedVessels', 'total', 'partial', 'rows', 'coverage']) || !key(s.key) ||
    !(sectionGroups as readonly unknown[]).includes(s.group) || !['RECORD', 'TASK', 'EXCEPTION'].includes(s.kind as string) ||
    !['AVAILABLE', 'NOT_COLLECTED', 'NOT_CONFIGURED', 'UNAVAILABLE', 'VESSEL_REQUIRED'].includes(s.state as string) || !count(s.readVessels) || !count(s.expectedVessels) ||
    s.readVessels > s.expectedVessels || typeof s.partial !== 'boolean' || !Array.isArray(s.rows) || s.rows.length > 25 ||
    // Only a source that was read has a count and rows; every other state names its reason.
    (s.state === 'AVAILABLE' ? !count(s.total) || s.rows.length !== Math.min(s.total, 25) || s.reason !== null : s.total !== null || s.rows.length > 0 || !code(s.reason))) fail()
  // Without an approved list there is no ratio, and an empty list never counts as complete.
  const k = s.coverage
  if (k !== null && (!object(k) || !exact(k, ['covered', 'required', 'rule']) || !count(k.covered) || !count(k.required) || k.required === 0 || k.covered > k.required || !ruleRef(k.rule) || s.state !== 'AVAILABLE')) fail()
  const rows = s.rows.map(row => decodeRow(row, vessels))
  if (rows.some(row => row.section !== s.key)) fail()
  return { ...s, rows } as CommandSection
}

export function decodeCommandDashboard(x: unknown, screen: CommandScreenId, vesselId?: string): CommandDashboard {
  if (!object(x) || !exact(x, ['contractVersion', 'screenId', 'scope', 'asOf', 'vesselId', 'vessels', 'context', 'openTasks', 'indicators', 'sections', 'queue', 'links', 'canSearch']) ||
    x.contractVersion !== 'command-dashboard.v1' || x.screenId !== screen || x.scope !== commandScopes[screen] || typeof x.asOf !== 'string' || !timestamp(x.asOf) || x.vesselId !== (vesselId ?? null) ||
    !Array.isArray(x.context) || x.context.length > contextKeys.length || !object(x.openTasks) || !exact(x.openTasks, ['value', 'partial']) || !(x.openTasks.value === null || count(x.openTasks.value)) ||
    typeof x.openTasks.partial !== 'boolean' || !Array.isArray(x.indicators) || x.indicators.length > 32 || !Array.isArray(x.sections) || x.sections.length > 32 ||
    !Array.isArray(x.queue) || x.queue.length > 25 || !Array.isArray(x.links) || x.links.length > 32 || typeof x.canSearch !== 'boolean') fail()
  const vessels = decodeVessels(x.vessels), known = new Set(vessels.map(v => v.id))
  if (vesselId && (vessels.length !== 1 || vessels[0].id !== vesselId)) fail()
  for (const f of x.context as unknown[])
    if (!object(f) || !exact(f, ['key', 'state', 'value']) || !(contextKeys as readonly unknown[]).includes(f.key) || !['RECORDED', 'NOT_RECORDED', 'WITHHELD', 'UNREADABLE'].includes(f.state as string) ||
      (f.state === 'RECORDED' ? !text(f.value) : f.value !== null)) fail()
  const indicators = x.indicators.map(row => decodeIndicator(row, known, vesselId)), sections = x.sections.map(s => decodeSection(s, known)), queue = x.queue.map(row => decodeRow(row, known))
  const shown = new Set(sections.filter(s => s.state === 'AVAILABLE' && s.kind !== 'RECORD').map(s => s.key))
  if (new Set(sections.map(s => s.key)).size !== sections.length || new Set(indicators.map(i => i.metric.metricId)).size !== indicators.length || queue.some(row => !shown.has(row.section)) ||
    // A vessel screen without a vessel carries no work list at all.
    x.scope === 'VESSEL_REQUIRED' && !vesselId && (sections.length > 0 || indicators.length > 0 || queue.length > 0)) fail()
  const links: CommandLink[] = []
  for (const l of x.links as unknown[]) {
    if (!object(l) || !exact(l, ['key', 'href', 'group']) || typeof l.key !== 'string' || links.some(other => other.key === l.key) || typeof l.href !== 'string' ||
      // Same closed menu contract as the role lenses; utilities outside the lens catalog keep their plain route.
      l.href !== (Object.hasOwn(lensLabels, l.key) ? lensHref(l.key, vesselId ?? null) : '/app/' + l.key) || !internal(l.href) || l.group !== (reviewKeys.includes(l.key) ? 'review' : 'daily')) fail()
    links.push({ key: l.key, href: l.href })
  }
  return { screenId: screen, asOf: x.asOf, vesselId: vesselId ?? null, vessels, context: x.context as CommandFact[], openTasks: x.openTasks as CommandDashboard['openTasks'], indicators, sections, queue, links, canSearch: x.canSearch }
}

// /app/<screen>[?vessel=<id>]. Own and tenant screens take no vessel; anything else is refused, never silently widened.
// UX-OPS-GRID: a record screen also takes its grid query and the address of one record (operation-record-route.ts).
export function readCommandRoute(href: string): { screen: CommandScreenId | null; vessel: string | null; invalid: boolean; record?: RecordRoute } {
  const url = new URL(href, window.location.origin), id = /^\/app\/([a-z0-9-]+)\/?$/.exec(url.pathname)?.[1], p = url.searchParams, vessel = p.get('vessel')
  const screen = id && Object.hasOwn(commandScopes, id) ? id as CommandScreenId : null
  const record = screen ? readRecordRoute(screen, p) : null
  const invalid = !screen || record === null || p.getAll('vessel').length > 1 || vessel !== null && (!isGuid(vessel) || !commandScopes[screen].startsWith('VESSEL'))
  return { screen, vessel: invalid ? null : vessel?.toLowerCase() ?? null, invalid, ...(!invalid && isRecordScreen(screen) ? { record } : {}) }
}

export const readCommandDashboard = async (screen: CommandScreenId, signal: AbortSignal, vesselId?: string) =>
  decodeCommandDashboard(await request<unknown>(`command-dashboards/${screen}${vesselId ? `?vesselId=${encodeURIComponent(vesselId)}` : ''}`, signal), screen, vesselId)
