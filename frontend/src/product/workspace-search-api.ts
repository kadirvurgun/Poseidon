import { ApiError, request } from './api'
import type { components } from '../generated/api'
import { isGuid } from './identifiers'

export type SearchItem = components['schemas']['SearchItemDto']
export type SearchPage = { items: SearchItem[]; offset: number; limit: number; hasMore: boolean }
export const searchPageSize = 25
export const searchMaxOffset = 100000
const destinations: Readonly<Record<string, string>> = {
  'operational-downtime': '/app/operational-downtime',
  'regulatory-library': '/app/regulatory-library', 'compliance-workspace': '/app/compliance-workspace', 'regulatory-control': '/app/regulatory-control', 'unified-regulatory': '/app/unified-regulatory', 'regulatory-coverage-matrix': '/app/regulatory-coverage-matrix', 'requirement-master': '/app/requirement-master', 'regulatory-trace': '/app/regulatory-trace', applicability: '/app/applicability', 'regulatory-source-governance': '/app/regulatory-source-governance', 'ism-requirements': '/app/ism-requirements', 'ism-atomic': '/app/ism-atomic', 'ism-complete-map': '/app/ism-complete-map', 'solas-control': '/app/solas-control', 'solas-chapters': '/app/solas-chapters', 'stcw-control': '/app/stcw-control', 'mlc-control': '/app/mlc-control', 'marpol-control': '/app/marpol-control', 'regulatory-corpus': '/app/regulatory-corpus', 'regulatory-schema': '/app/regulatory-schema', 'regulatory-change-register': '/app/regulatory-change-register', 'regulatory-versioning': '/app/regulatory-versioning', 'regulatory-impact': '/app/regulatory-impact', 'regulatory-change-radar': '/app/regulatory-change-radar',
  'why-engine': '/app/why-engine', 'operational-control-library': '/app/operational-control-library', 'verification-gates': '/app/verification-gates', 'applicability-rule-builder': '/app/applicability-rule-builder',
  'command-center': '/app/command-center', 'production-home': '/app/production-home', 'command-bridge': '/app/command-bridge', 'fleet-dashboard': '/app/fleet-dashboard', 'vessel-dashboard': '/app/vessel-dashboard', 'master-dashboard': '/app/master-dashboard', 'dpa-dashboard': '/app/dpa-dashboard', 'chief-engineer-dashboard': '/app/chief-engineer-dashboard', 'chief-officer-dashboard': '/app/chief-officer-dashboard', 'crew-dashboard': '/app/crew-dashboard', 'auditor-dashboard': '/app/auditor-dashboard', 'admin-dashboard': '/app/admin-dashboard',
  'my-vessel': '/app/my-vessel', 'tug-workspace': '/app/tug-workspace', 'operations-workspace': '/app/operations-workspace',
  'ship-operations': '/app/ship-operations', 'vessel-type-hub': '/app/vessel-type-hub', 'tanker-workspace': '/app/tanker-workspace',
  'oil-tanker-workspace': '/app/oil-tanker-workspace', 'chemical-tanker-workspace': '/app/chemical-tanker-workspace', 'gas-tanker-workspace': '/app/gas-tanker-workspace',
  'cargo-applicability': '/app/cargo-applicability', 'imdg-control': '/app/imdg-control', 'bulk-cargo-readiness': '/app/bulk-cargo-readiness', 'dangerous-goods-response': '/app/dangerous-goods-response',
  'bulk-workspace': '/app/bulk-workspace', 'container-workspace': '/app/container-workspace', 'special-ship-profile': '/app/special-ship-profile',
  'voyage-live': '/app/voyage-live', 'arrival-readiness': '/app/arrival-readiness', 'environmental-ops': '/app/environmental-ops',
  'colreg-navigation': '/app/colreg-navigation', 'watch-handover': '/app/watch-handover',
  'controlled-knowledge': '/app/controlled-knowledge', 'evidence-quality': '/app/evidence-quality', 'integration-hub': '/app/integration-hub', 'connector-catalog': '/app/connector-catalog', 'integration-mapping': '/app/integration-mapping', 'workflow-engine': '/app/workflow-engine', 'integration-events': '/app/integration-events', 'decision-center': '/app/decision-center', 'mobile-operations': '/app/mobile-operations', 'recommendation-inbox': '/app/recommendation-inbox', 'safety-digital-twin': '/app/safety-digital-twin', 'future-regulation-sandbox': '/app/future-regulation-sandbox', 'regulatory-ai-governance': '/app/regulatory-ai-governance', 'recognition-review': '/app/recognition-review', 'reward-and-incentive': '/app/reward-and-incentive', 'safety-culture-pulse': '/app/safety-culture-pulse', 'customer-value': '/app/customer-value', 'poseidon-copilot': '/app/poseidon-copilot', 'mobile-task-center': '/app/mobile-task-center', 'seafarer-welfare': '/app/seafarer-welfare', 'confidential-reporting': '/app/confidential-reporting', 'qr-asset-scan': '/app/qr-asset-scan', 'crew-competence': '/app/crew-competence', 'management-review': '/app/management-review', 'management-governance': '/app/management-governance', 'pilot-mode': '/app/pilot-mode', 'production-readiness': '/app/production-readiness', 'cyber-incident': '/app/cyber-incident', 'cyber-control': '/app/cyber-control', 'cyber-readiness': '/app/cyber-readiness', 'cyber-readiness-dashboard': '/app/cyber-readiness-dashboard',
  'psc-readiness-2026': '/app/psc-readiness-2026', 'statutory-readiness': '/app/statutory-readiness', 'cert-document-register': '/app/cert-document-register', 'inspection-memory': '/app/inspection-memory', 'assurance-review': '/app/assurance-review', 'auditor-mode': '/app/auditor-mode', 'ism-certification': '/app/ism-certification', 'mlc-certification': '/app/mlc-certification', 'isps-security': '/app/isps-security', 'bwm-compliance': '/app/bwm-compliance', 'loadline-control': '/app/loadline-control', 'environmental-records': '/app/environmental-records',
  'executive-dashboard': '/app/executive-dashboard', 'analytics-reports': '/app/analytics-reports', 'metric-catalog': '/app/metric-catalog',
  'risk-assessment': '/app/risk-assessment', 'risk-template-library': '/app/risk-template-library', 'high-risk-work': '/app/high-risk-work', 'ptw-center': '/app/ptw-center', 'idea-inbox': '/app/idea-inbox', 'idea-new': '/app/idea-new', 'idea-evaluation': '/app/idea-evaluation', 'idea-benefit': '/app/idea-benefit', 'idea-history': '/app/idea-history', 'risk-register': '/app/risk-register', 'risk-periodic-review': '/app/risk-periodic-review', 'risk-control-matrix': '/app/risk-control-matrix', 'action-plan': '/app/action-plan', 'safety-register': '/app/safety-register', 'safety-events': '/app/safety-events', 'data-trust-center': '/app/data-trust-center', 'industry-assurance': '/app/industry-assurance', 'towage-plan': '/app/towage-plan', 'towage-execution': '/app/towage-execution', 'tug-daily-log': '/app/tug-daily-log', 'tug-operation-history': '/app/tug-operation-history', 'tug-operations-offline': '/app/tug-operations-offline', 'tug-demo-journey': '/app/tug-demo-journey', 'drydock-planning': '/app/drydock-planning', 'towage-risk-briefing': '/app/towage-risk-briefing',
  'work-order-center': '/app/work-order-center', 'critical-spares': '/app/critical-spares',
  'safety-inbox': '/app/safety-inbox', 'safety-workspace': '/app/safety-workspace', 'safety-command': '/app/safety-command', 'dpa-bridge': '/app/dpa-bridge', 'masters-command': '/app/masters-command', 'management-of-change': '/app/management-of-change', 'emergency-readiness': '/app/emergency-readiness', 'safety-barrier-health': '/app/safety-barrier-health', 'safety-intelligence': '/app/safety-intelligence', 'safety-performance': '/app/safety-performance', 'fleet-control-tower': '/app/fleet-control-tower', 'fleet-risk-clusters': '/app/fleet-risk-clusters', 'fleet-learning': '/app/fleet-learning', 'my-safety-impact': '/app/my-safety-impact',
  'supplier-master': '/app/supplier-master', 'stock-ledger': '/app/stock-ledger', 'stock-locations': '/app/stock-locations', 'purchase-requisitions': '/app/purchase-requisitions', 'purchase-rfqs': '/app/purchase-rfqs', 'purchase-orders': '/app/purchase-orders', 'purchase-approval-limits': '/app/purchase-approval-limits', 'finance-budgets': '/app/finance-budgets', 'finance-invoices': '/app/finance-invoices', 'supplier-portal-links': '/app/supplier-portal-links', 'finance-settings': '/app/finance-settings', payroll: '/app/payroll', 'payroll-expenses': '/app/payroll-expenses', 'payroll-allotments': '/app/payroll-allotments', 'wage-scales': '/app/wage-scales', 'technical-workspace': '/app/technical-workspace', 'asset-reliability': '/app/asset-reliability', 'job-pool': '/app/job-pool', 'maintenance-history': '/app/maintenance-history', 'running-hours-meter': '/app/running-hours-meter', 'condition-monitoring': '/app/condition-monitoring', 'reliability-analytics': '/app/reliability-analytics', 'spare-parts-catalog': '/app/spare-parts-catalog', 'inventory-stock': '/app/inventory-stock', 'supplier-order-tracking': '/app/supplier-order-tracking',
  'pms-command-center': '/app/pms-command-center', 'departure-signoff': '/app/departure-signoff', 'regulatory-review': '/app/regulatory-review', 'service-engineer-report': '/app/service-engineer-report',
  'voice-event-draft': '/app/voice-event-draft', 'document-compare': '/app/document-compare', 'role-uat': '/app/role-uat', 'pilot-gate': '/app/pilot-gate', 'pilot-program': '/app/pilot-program', 'user-admin': '/app/user-admin', 'account': '/app/account', 'identity-admin': '/app/identity-admin', 'platform-admin': '/app/platform-admin', 'tenant-configuration': '/app/tenant-configuration', 'system-lookups': '/app/system-lookups', 'system-branding': '/app/system-branding', 'report-builder': '/app/report-builder', 'permission-matrix': '/app/permission-matrix',
  defects: '/app/defects', 'people-workspace': '/app/people-workspace', 'crew-assignments': '/app/crew-assignments',
  'position-definitions': '/app/position-definitions', 'training-plan': '/app/training-plan', 'crew-qualification-review': '/app/crew-qualification-review', 'crew-hr-dashboard': '/app/crew-hr-dashboard',
  'competency-pool': '/app/competency-pool', 'competency-management': '/app/competency-management', 'watchkeeping': '/app/watchkeeping', 'emergency-role-readiness': '/app/emergency-role-readiness', 'crew-eligibility': '/app/crew-eligibility', 'crew-rotation-planner': '/app/crew-rotation-planner', 'ocimf-crew-matrix': '/app/ocimf-crew-matrix', 'fatigue-intelligence': '/app/fatigue-intelligence',
  'fuel-bunker-log': '/app/fuel-bunker-log', 'port-activity-sof': '/app/port-activity-sof',
  'certificate-command-center': '/app/certificate-command-center', 'renewal-workflow': '/app/renewal-workflow',
  'pre-survey-checklist': '/app/pre-survey-checklist', 'survey-planner': '/app/survey-planner',
  'noon-report': '/app/noon-report', 'deck-daily-log': '/app/deck-daily-log', 'engine-daily-log': '/app/engine-daily-log',
  today: '/app/today', companies: '/app/companies', fleet: '/app/fleet',
  sources: '/app/sources', requirements: '/app/requirements', audit: '/app/audit', 'audit-ready': '/app/audit-ready',
  'tug-command': '/app/tug-command', 'tug-job-board': '/app/tug-job-board', 'tug-job-intake': '/app/tug-job-intake',
  'tug-assignment': '/app/tug-assignment', 'tug-readiness': '/app/tug-readiness', 'tug-equipment-readiness': '/app/tug-equipment-readiness', 'tug-crew-readiness': '/app/tug-crew-readiness', 'tug-weather': '/app/tug-weather',
  'system-health': '/app/system-health',
  'notification-escalation': '/app/notification-escalation',
  'offline-conflict-center': '/app/offline-conflict-center',
}
export const isSeparateWorkspaceDestination = (href: string) =>
  /^\/app\/(regulatory-library|compliance-workspace|regulatory-control|unified-regulatory|regulatory-coverage-matrix|requirement-master|regulatory-trace|applicability|regulatory-source-governance|ism-requirements|ism-atomic|ism-complete-map|solas-control|solas-chapters|stcw-control|mlc-control|marpol-control|regulatory-corpus|regulatory-schema|regulatory-change-register|regulatory-versioning|regulatory-impact|regulatory-change-radar)$/.test(href) ||
  /^\/app\/(command-center|production-home|command-bridge|fleet-dashboard|vessel-dashboard|master-dashboard|dpa-dashboard|chief-engineer-dashboard|chief-officer-dashboard|crew-dashboard|auditor-dashboard|admin-dashboard)$/.test(href) ||
  /^\/app\/(my-vessel|tug-workspace|operations-workspace|ship-operations|vessel-type-hub|tanker-workspace|oil-tanker-workspace|chemical-tanker-workspace|gas-tanker-workspace|bulk-workspace|cargo-applicability|imdg-control|bulk-cargo-readiness|dangerous-goods-response|container-workspace|special-ship-profile|voyage-live|arrival-readiness|environmental-ops|colreg-navigation|watch-handover)$/.test(href) ||
  /^\/app\/(controlled-knowledge|evidence-quality|integration-hub|decision-center|mobile-operations|safety-digital-twin|regulatory-ai-governance|recognition-review|reward-and-incentive|safety-culture-pulse|customer-value|poseidon-copilot|mobile-task-center|seafarer-welfare|confidential-reporting|management-review|management-governance|pilot-mode|production-readiness|cyber-incident|cyber-control|cyber-readiness|cyber-readiness-dashboard|connector-catalog|integration-mapping|workflow-engine|integration-events)$/.test(href) ||
  /^\/app\/(psc-readiness-2026|statutory-readiness|cert-document-register|inspection-memory|assurance-review|auditor-mode|ism-certification|mlc-certification|isps-security|bwm-compliance|loadline-control|environmental-records|why-engine|operational-control-library|verification-gates|applicability-rule-builder)$/.test(href) ||
  /^\/app\/(safety-inbox|safety-workspace|safety-command|dpa-bridge|masters-command|management-of-change|emergency-readiness|safety-barrier-health|safety-intelligence)(?:\/[0-9a-f-]{36})?$/.test(href) || /^\/app\/(safety-performance|fleet-control-tower|fleet-risk-clusters|fleet-learning|my-safety-impact)$/.test(href) ||
  href === '/app/executive-dashboard' || href === '/app/analytics-reports' || /^\/app\/analytics-reports\/std-(0[1-9]|10)$/.test(href) || href === '/app/metric-catalog' ||
  href === '/app/audit-ready' || /^\/app\/audit-ready\/[0-9a-f-]{36}$/.test(href) ||
  href === '/app/operational-downtime' || /^\/app\/operational-downtime\/[0-9a-f-]{36}$/.test(href) ||
  href === '/app/risk-assessment' || /^\/app\/risk-assessment\/[0-9a-f-]{36}$/.test(href) || href === '/app/risk-template-library' ||
  href === '/app/departure-signoff' || /^\/app\/departure-signoff\/[0-9a-f-]{36}$/.test(href) ||
  href === '/app/regulatory-review' || /^\/app\/regulatory-review\/[0-9a-f-]{36}$/.test(href) ||
  /^\/app\/(technical-workspace|asset-reliability|job-pool|maintenance-history|running-hours-meter|condition-monitoring|reliability-analytics|spare-parts-catalog|inventory-stock|supplier-order-tracking|qr-asset-scan|crew-competence|recommendation-inbox|future-regulation-sandbox)(?:\/[0-9a-f-]{36})?$/.test(href) ||
  href === '/app/pms-command-center' || /^\/app\/pms-command-center\/[0-9a-f-]{36}$/.test(href) || href === '/app/service-engineer-report' || /^\/app\/service-engineer-report\/[0-9a-f-]{36}$/.test(href) ||
  href === '/app/voice-event-draft' || /^\/app\/voice-event-draft\/[0-9a-f-]{36}$/.test(href) || href === '/app/document-compare' || href === '/app/role-uat' || href === '/app/pilot-gate' || href === '/app/pilot-program' || href === '/app/user-admin' || href === '/app/account' || href === '/app/identity-admin' || href === '/app/platform-admin' || href === '/app/user-admin/new' || /^\/app\/(system-lookups|system-branding|report-builder|permission-matrix)$/.test(href) || href === '/app/tenant-configuration' || /^\/app\/user-admin\/[0-9a-f-]{36}$/.test(href) || /^\/app\/pilot-program\/[0-9a-f-]{36}$/.test(href) || /^\/app\/document-compare\/[0-9a-f-]{36}$/.test(href) ||
  /^\/app\/people-workspace(?:\/(?:new|organization|positions|leave(?:\/(?:types|away|absences))?|contracts(?:\/(?:types|leaving|transfers))?|shifts(?:\/templates)?|[0-9a-f-]{36}|(?:organization|employment)\/[0-9a-f-]{36}))?$/.test(href) ||
  /^\/app\/competency-pool(?:\/(?:new|[0-9a-f-]{36}))?$/.test(href) ||
  /^\/app\/(competency-management|watchkeeping|emergency-role-readiness|crew-eligibility|crew-rotation-planner|ocimf-crew-matrix|fatigue-intelligence)(?:\/[0-9a-f-]{36})?$/.test(href) ||
  /^\/app\/crew-assignments(?:\/(?:new|[0-9a-f-]{36}))?$/.test(href) ||
  /^\/app\/(position-definitions|training-plan|crew-qualification-review|crew-hr-dashboard)$/.test(href) ||
  href === '/app/work-order-center' || href === '/app/critical-spares' || /^\/app\/work-order-center\/[0-9a-f-]{36}$/.test(href) ||
  href === '/app/defects' || /^\/app\/defects\/[0-9a-f-]{36}$/.test(href) ||
  href === '/app/fuel-bunker-log' || href === '/app/port-activity-sof' || /^\/app\/(fuel-bunker-log|port-activity-sof)\/[0-9a-f-]{36}$/.test(href) || href === '/app/certificate-command-center' || href === '/app/renewal-workflow' || /^\/app\/(certificate-command-center|renewal-workflow)\/[0-9a-f-]{36}$/.test(href) || href === '/app/pre-survey-checklist' || href === '/app/survey-planner' || /^\/app\/pre-survey-checklist\/[0-9a-f-]{36}$/.test(href) || href === '/app/noon-report' || href === '/app/deck-daily-log' || href === '/app/engine-daily-log' || /^\/app\/(noon-report|deck-daily-log|engine-daily-log)\/[0-9a-f-]{36}$/.test(href) || href === '/app/tug-command' || href === '/app/tug-job-board' || href === '/app/tug-job-intake' || href === '/app/tug-assignment' || href === '/app/tug-readiness' || href === '/app/tug-equipment-readiness' || href === '/app/tug-crew-readiness' || href === '/app/tug-weather' || href === '/app/system-health' || href === '/app/notification-escalation' || href === '/app/offline-conflict-center'
const object = (value: unknown): value is Record<string, unknown> =>
  value !== null && typeof value === 'object' && !Array.isArray(value)
const exact = (value: Record<string, unknown>, keys: string[]) =>
  Object.keys(value).length === keys.length && keys.every(key => Object.hasOwn(value, key))
const safeText = (value: unknown, max: number): value is string =>
  typeof value === 'string' && value.trim().length > 0 && value.length <= max &&
  !Array.from(value).some(c => c.charCodeAt(0) < 32 || (c.charCodeAt(0) >= 127 && c.charCodeAt(0) <= 159))
const offsetValid = (value: number) => Number.isSafeInteger(value) && value >= 0 && value <= searchMaxOffset
function invalid(): never { throw new ApiError(502, 'invalid_search_contract') }

// This verifies transport/context consistency; current server permissions still authorize every read.
export function decodeSearchPage(value: unknown, offset: number): SearchPage {
  if (!offsetValid(offset) || !object(value) || !exact(value, ['items', 'offset', 'limit', 'hasMore']) ||
    value.offset !== offset || value.limit !== searchPageSize || typeof value.hasMore !== 'boolean' ||
    !Array.isArray(value.items) || value.items.length > searchPageSize ||
    (value.hasMore && value.items.length !== searchPageSize)) invalid()
  const identities = new Set<string>()
  const items: SearchItem[] = []
  for (const item of value.items) {
    if (!object(item) || !exact(item, ['key', 'href', 'label', 'kind']) ||
      !safeText(item.key, 64) || !safeText(item.label, 267) || typeof item.href !== 'string') invalid()
    if (item.kind === 'Destination') {
      if (!Object.hasOwn(destinations, item.key) || destinations[item.key] !== item.href) invalid()
    } else if (item.kind === 'Ship' || item.kind === 'Tug') {
      if (!isGuid(item.key) || item.href !== `/app/fleet/${item.key}`) invalid()
    } else invalid()
    // A vessel cannot appear twice under different kinds or GUID casing.
    const identity = `${item.kind === 'Destination' ? 'destination' : 'vessel'}:${item.key.toLowerCase()}`
    if (identities.has(identity)) invalid()
    identities.add(identity)
    items.push({ key: item.key, href: item.href, label: item.label, kind: item.kind })
  }
  return { items, offset, limit: searchPageSize, hasMore: value.hasMore }
}

export async function searchWorkspace(query: string, offset: number, signal: AbortSignal): Promise<SearchPage> {
  if (!offsetValid(offset) || query.length > 100 || Array.from(query).some(c => c.charCodeAt(0) < 32 || (c.charCodeAt(0) >= 127 && c.charCodeAt(0) <= 159))) invalid()
  return decodeSearchPage(await request<unknown>(`workspace/search?q=${encodeURIComponent(query)}&offset=${offset}&limit=${searchPageSize}`, signal), offset)
}
