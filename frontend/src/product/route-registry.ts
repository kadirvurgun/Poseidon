import { isGuid } from './identifiers'
import { screenIdTarget } from './screen-id-routes'
import { commandScopes } from './command-dashboard-api'
import { regulatoryScreenKeys } from './workspace-lens-api'
import { aliasRoutes, missingRoutes } from './route-aliases'

// PO-UAT U-16/U-17/U-09/U-01 (05.12.2026): one registry of every /app screen ID and of the address form its page reads.
//
// Canonical vessel context: the page's own reader decides the form. Most screens (command, regulatory, tug, towage,
// safety events, data trust, system pages) read `?vessel=<id>`; record-list screens whose address already carries a
// record after the vessel (crew roster, maintenance plan, work orders, PMS, technical, safety work, daily logs, ...)
// read `/<vessel>`. The OTHER form is never an error: resolveAppRoute rewrites it (history.replaceState) to the form
// the page reads, so the vessel switcher, a bookmark, the menu and a typed address all open the same page.
//
//   query  – vessel in `?vessel=` (or `param`); `/app/<id>/<guid>` is rewritten to the query form.
//   path   – vessel as the first path segment; `/app/<id>?vessel=<guid>` is rewritten to the path form.
//   fixed  – the page reads its whole server-side scope (tenant, self or fleet); a vessel in the address is dropped.
//   none   – the page owns its address (records, tabs); nothing is rewritten.
export type VesselForm = 'query' | 'path' | 'fixed' | 'none'
export type RouteEntry = { form: VesselForm; param?: string; required?: boolean }

const q = (param = 'vessel'): RouteEntry => ({ form: 'query', ...(param === 'vessel' ? {} : { param }) })
const p: RouteEntry = { form: 'path' }
const req: RouteEntry = { form: 'path', required: true }
const fixed: RouteEntry = { form: 'fixed' }
const none: RouteEntry = { form: 'none' }

const screens: Record<string, RouteEntry> = {
  // ProductApp tabs.
  today: p, fleet: p, companies: none, sources: none, requirements: none, audit: none,
  // Pages without a vessel in their address.
  help: none, 'accept-invitation': none, 'ship-demo': p, 'data-reconciliation': req,
  // Tug and towage: vessel in the query; tug-job-detail carries the job in its path and the tug in its query.
  'tug-command': q(), 'tug-job-board': q(), 'tug-job-intake': q(), 'tug-job-detail': none, 'tug-assignment': q(), 'tug-readiness': q(),
  'tug-equipment-readiness': q(), 'tug-crew-readiness': q(), 'tug-weather': none, 'towage-plan': q(), 'towage-risk-briefing': q(), 'towage-execution': q(),
  'tug-daily-log': q(), 'tug-operation-history': q(), 'tug-operations-offline': q(), 'tug-demo-journey': q(), 'drydock-planning': q(),
  'system-health': q(), 'notification-escalation': q(), 'offline-conflict-center': q(), 'offline-policy-settings': none,
  'safety-events': q(), 'confidential-reporting': q(), 'data-trust-center': q(), 'industry-assurance': q(), 'executive-dashboard': q(),
  'high-risk-work': q('vesselId'),
  // PTW: the register reads an optional ?vessel=; the record screens read ?vessel= and ?permit=.
  'ptw-center': q(), 'ptw-application': q(), 'ptw-hazard-controls': q(), 'ptw-isolation': q(), 'ptw-gas-check': q(), 'ptw-approval': q(), 'ptw-closeout': q(),
  // Vessel in the path: the record lists.
  'risk-assessment': p, 'operational-downtime': p, 'audit-ready': p, 'departure-signoff': p, 'regulatory-review': p, 'pms-command-center': p,
  'safety-inbox': p, 'safety-workspace': p, 'safety-command': p, 'dpa-bridge': p, 'masters-command': p, 'management-of-change': p,
  'emergency-readiness': p, 'safety-barrier-health': p, 'safety-intelligence': p, 'control-effectiveness': p,
  'technical-workspace': p, 'asset-reliability': p, 'equipment-component-profile': p, 'job-pool': p, 'maintenance-history': p,
  'running-hours-meter': p, 'condition-monitoring': p, 'reliability-analytics': p, 'spare-parts-catalog': p, 'inventory-stock': p,
  'supplier-order-tracking': p, 'qr-asset-scan': p, 'service-engineer-report': p, 'voice-event-draft': p, 'document-compare': p,
  'work-order-center': p, defects: p, 'critical-spares': p, 'fuel-bunker-log': p, 'port-activity-sof': p, 'noon-report': p,
  'deck-daily-log': p, 'engine-daily-log': p, 'certificate-command-center': p, 'renewal-workflow': p, 'pre-survey-checklist': p,
  'recommendation-inbox': p, 'future-regulation-sandbox': p,
  'competency-management': p, 'crew-competence': p, watchkeeping: p, 'emergency-role-readiness': p, 'crew-eligibility': p,
  'crew-rotation-planner': p, 'ocimf-crew-matrix': p, 'fatigue-intelligence': p,
  // U-17: these pages exist only for one vessel; without it the vessel picker opens instead of an access error.
  'training-position-matrix': req, 'safe-manning': req,
  'excel-migration': req,
  // UX-OPS-GRID, UX-PEOPLE-GRID: without a vessel these open the list of every vessel.
  'crew-roster': p, 'crew-certificates': p,
  'equipment-hierarchy': p, 'maintenance-plan': p,
  // Pages that read their whole scope or own their address.
  'safety-performance': fixed, 'fleet-control-tower': fixed, 'fleet-risk-clusters': fixed, 'fleet-learning': fixed, 'my-safety-impact': fixed,
  'survey-planner': fixed, 'risk-template-library': fixed, 'analytics-reports': none, 'metric-catalog': fixed,
  'management-review': none, 'management-governance': none, 'connector-catalog': none, 'integration-mapping': none, 'workflow-engine': none,
  // REWARD-INCENTIVE-20261207: the reward page owns its address (?tab= and ?id=).
  'reward-and-incentive': none, 'recognition-review': none, 'competency-pool': none, 'people-workspace': none, 'crew-assignments': none, 'user-admin': none,
  // IDENTITY-LOCAL-01: own account, identity administration, tenancy/platform; sign-in and e-mailed token pages are public.
  // MD-01: the vessel definitions page owns its address (/new, /<id>, /<id>/edit, grid query).
  'vessel-registry': none,
  'fleet-groups': none,
  'vessel-types': none,
  'part-catalog': none,
  'training-types': none, 'credential-types': none, 'due-notices': none, 'approval-inbox': none,
  // NP-12: every purchasing and stock page owns its address (/new?vessel=, /<id>, /<id>/edit, grid query).
  'supplier-master': none, 'stock-ledger': none, 'stock-locations': none, 'purchase-requisitions': none, 'purchase-rfqs': none, 'purchase-orders': none, 'purchase-approval-limits': none,
  // NP-13: finance and supplier portal pages own their address; the public supplier portal reads its link from the fragment.
  'finance-budgets': none, 'finance-invoices': none, 'supplier-portal-links': none, 'finance-settings': none, 'supplier-portal': none,
  // NP-14: payroll pages own their address.
  payroll: none, 'payroll-expenses': none, 'payroll-allotments': none, 'wage-scales': none,
  'equipment-types': none,
  // RAD-005: the digital infrastructure inventory owns its address (/new?vessel=, /<id>, /<id>/edit, grid query).
  'digital-assets': none,
  // PS-VDR-AN-01: the VDR page owns its address (?tab=, ?device=, /<caseId>?vessel=).
  vdr: none,
  'api-keys': none, 'ais-map': q(),
  // RAD-008-S1: the remote operations page owns its address (?vessel=, /<intervention>?vessel=&action=).
  'remote-operations': none,
  // RAD-003-B: the cyber resilience center owns its address (/tests, grid query).
  'cyber-resilience': none,
  // RAD-012: the emission applicability page owns its address (grid query, /<vessel>).
  'emission-applicability': none,
  // NP-05: the fuel report page owns ?vessel=&record=&mode=; the factor sets own ?set=&new=&mode=.
  'emissions': none, 'emission-factors': none,
  // NP-11: the page owns its address (?vessel=&record=&mode=, grid query).
  'appraisal-templates': none,
  // NP-11: the page owns its address (?vessel=&record=&mode=, grid query).
  'crew-appraisals': none,
  // NP-06 / NP-09: the own profile, the self-service review queue and the starter templates read no address parameter.
  'my-profile': fixed, 'self-service-reviews': fixed, 'risk-starters': fixed,
  // NP-11: the page owns its address (?vessel=&record=&mode=, grid query).
  'master-sms-review': none,
  'setup-checklist': none,
  // MD-03: company lists (ports, suppliers, permit work types, required certificates) as Definitions pages.
  ports: none, suppliers: none, 'ptw-work-types': none, 'required-certificates': none,
  account: none, 'identity-admin': none, 'platform-admin': none, 'sign-in': none, 'reset-password': none, 'verify-email': none,
  'tenant-configuration': none, 'role-uat': none, 'pilot-gate': none, 'pilot-program': none,
  // IDEAS-RISK (05.12.2026, U-01): employee ideas (company scope, record in ?id=), the fleet risk register and periodic review,
  // the hazard x control matrix of one vessel and the action register of one vessel.
  'idea-inbox': none, 'idea-new': none, 'idea-evaluation': none, 'idea-benefit': none, 'idea-history': none,
  'risk-register': fixed, 'risk-periodic-review': fixed, 'risk-control-matrix': req, 'action-plan': q(),
  // UAT5 design 004: the cross-type safety record list reads an optional ?vessel= (none: the whole vessel scope).
  'safety-register': q(),
  // v6 configuration screens (wave 10): tenant code lists and added fields, saved reports, branding, the read-only access matrix.
  'system-lookups': none, 'dynamic-fields': none, 'report-builder': none, 'saved-reports': none, 'scheduled-reports': none, 'system-branding': none,
  'permission-matrix': none, 'user-groups': none, 'users-mfa': none,
  // HR-PARTIAL-SCREENS-20261207: the tenant position catalog and HR dashboard read the tenant; the training plan reads an optional
  // ?vessel= (the matrix gaps of that vessel); qualification reviews own their address.
  'position-definitions': fixed, 'crew-hr-dashboard': fixed, 'training-plan': q(), 'crew-qualification-review': none,
}
// Command and role screens (one server read): vessel-scoped ones read `?vessel=`, the rest their own scope.
for (const [key, scope] of Object.entries(commandScopes)) screens[key] = scope.startsWith('VESSEL') ? q() : fixed
for (const key of regulatoryScreenKeys) screens[key] = q()

/** Every screen ID that opens its own page. */
export const routeEntries: Readonly<Record<string, RouteEntry>> = Object.freeze(screens)
/** Screen IDs whose page is another one (renames, detail screens, U-01 equivalents). */
export const aliasKeys: readonly string[] = Object.freeze([...Object.keys(aliasRoutes), 'poseidon-today', 'fleet-vessels', 'departure-readiness', 'events-learning',
  'evidence-graph', 'commercial-packages', 'seven-minute-demo', 'vessel-compliance-passport', 'crew-profile', 'work-order-detail', 'technical-requisition'])

export type RouteResolution =
  | { kind: 'screen'; id: string }
  | { kind: 'redirect'; href: string }
  | { kind: 'pick-vessel'; id: string; target: string }
  | { kind: 'not-found'; id: string | null }

// The bare workspace root (/app, /app/) has no screen segment: it is the home page, not an unknown address.
const segments = (pathname: string) => {
  const match = /^\/app(?:\/(.*))?$/.exec(pathname)
  return match ? (match[1] ?? '').replace(/\/$/, '').split('/').filter(Boolean) : null
}
const withQuery = (path: string, params: URLSearchParams) => path + (params.size ? `?${params}` : '')

/**
 * Resolves an /app address before any page mounts. A redirect is applied with replaceState (no extra history entry)
 * and resolved again; at most two rewrites happen (alias, then canonical vessel form).
 */
export function resolveAppRoute(pathname: string, search = ''): RouteResolution {
  const parts = segments(pathname)
  if (parts === null) return { kind: 'not-found', id: null }
  if (parts.length === 0) return { kind: 'screen', id: '' }
  const [id, ...rest] = parts
  const params = new URLSearchParams(search)
  // U-11 detail screens: a detail opened without its vessel asks for the vessel instead of opening a list elsewhere.
  if ((id === 'crew-profile' || id === 'vessel-compliance-passport') && rest.length === 0 && !params.size)
    return { kind: 'pick-vessel', id, target: id === 'crew-profile' ? '/app/crew-roster/{vessel}' : '/app/fleet/{vessel}/passport' }
  // U-26: a job detail without a job opens the job board of the same tug instead of a failed read with "Tekrar dene".
  if (id === 'tug-job-detail' && rest.length === 0) return { kind: 'redirect', href: withQuery('/app/tug-job-board', params) }
  // U-11/U-16: the detail screens read the vessel from their path; the query form is moved there first.
  if (['crew-profile', 'vessel-compliance-passport', 'work-order-detail', 'technical-requisition'].includes(id) && rest.length === 0 &&
    params.size === 1 && params.getAll('vessel').length === 1 && isGuid(params.get('vessel')))
    return { kind: 'redirect', href: `/app/${id}/${params.get('vessel')!.toLowerCase()}` }
  const renamed = screenIdTarget(pathname, search)
  if (renamed) return { kind: 'redirect', href: renamed }
  if (Object.hasOwn(aliasRoutes, id)) return { kind: 'redirect', href: aliasRoutes[id](rest, params) }
  if (Object.hasOwn(missingRoutes, id) || !Object.hasOwn(routeEntries, id)) return { kind: 'not-found', id }
  const entry = routeEntries[id], param = entry.param ?? 'vessel'
  if (entry.form === 'query' && rest.length === 1 && isGuid(rest[0]) && !params.has(param)) {
    params.set(param, rest[0].toLowerCase())
    return { kind: 'redirect', href: withQuery(`/app/${id}`, params) }
  }
  if (entry.form === 'query' && param !== 'vessel' && rest.length === 0 && !params.has(param) && params.getAll('vessel').length === 1 && isGuid(params.get('vessel'))) {
    params.set(param, params.get('vessel')!.toLowerCase())
    params.delete('vessel')
    return { kind: 'redirect', href: withQuery(`/app/${id}`, params) }
  }
  if (entry.form === 'path' && rest.length === 0 && params.getAll('vessel').length === 1 && isGuid(params.get('vessel'))) {
    const vessel = params.get('vessel')!.toLowerCase()
    params.delete('vessel')
    return { kind: 'redirect', href: withQuery(`/app/${id}/${vessel}`, params) }
  }
  if (entry.form === 'fixed' && (rest.length === 1 && isGuid(rest[0]) && !params.size || rest.length === 0 && [...params.keys()].every(k => k === 'vessel') && params.size > 0))
    return { kind: 'redirect', href: `/app/${id}` }
  if (entry.required && rest.length === 0 && !params.size) return { kind: 'pick-vessel', id, target: `/app/${id}/{vessel}` }
  return { kind: 'screen', id }
}

/** Address of a screen for one vessel in the form its page reads (vessel switcher, links); null for unknown screens. */
export function vesselHref(id: string, vessel: string): string | null {
  const entry = Object.hasOwn(routeEntries, id) ? routeEntries[id] : null
  if (!entry || !isGuid(vessel)) return null
  const v = vessel.toLowerCase()
  return entry.form === 'query' ? `/app/${id}?${entry.param ?? 'vessel'}=${v}` : entry.form === 'path' ? `/app/${id}/${v}` : `/app/${id}`
}

/** Applies every rewrite of resolveAppRoute to the current address with replaceState. */
export function canonicalizeLocation(): RouteResolution {
  for (let step = 0; step < 3; step++) {
    const result = resolveAppRoute(window.location.pathname, window.location.search)
    if (result.kind !== 'redirect') return result
    window.history.replaceState(window.history.state, '', result.href)
  }
  return resolveAppRoute(window.location.pathname, window.location.search)
}

/** Final address and resolution of an address (pure; used by the tests and by in-app navigation). */
export function settleAppRoute(href: string): { href: string; result: RouteResolution } {
  let current = href
  for (let step = 0; step < 3; step++) {
    const [pathname, search = ''] = current.split('?')
    const result = resolveAppRoute(pathname, search ? `?${search}` : '')
    if (result.kind !== 'redirect') return { href: current, result }
    current = result.href
  }
  const [pathname, search = ''] = current.split('?')
  return { href: current, result: resolveAppRoute(pathname, search ? `?${search}` : '') }
}
