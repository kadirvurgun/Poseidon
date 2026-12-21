import { useEffect, useState } from 'react'
import { ApiError, request } from './api'
import type { Session } from './directory-contract'
import { useWorkspaceRevalidation } from './use-workspace-revalidation'

export type EnterpriseDestination = { key: string; href: string }
const destinations: Record<string, string> = { 'regulatory-library': '/app/regulatory-library', 'compliance-workspace': '/app/compliance-workspace', 'regulatory-control': '/app/regulatory-control', 'unified-regulatory': '/app/unified-regulatory', 'regulatory-coverage-matrix': '/app/regulatory-coverage-matrix', 'requirement-master': '/app/requirement-master', 'regulatory-trace': '/app/regulatory-trace', applicability: '/app/applicability', 'regulatory-source-governance': '/app/regulatory-source-governance', 'ism-requirements': '/app/ism-requirements', 'ism-atomic': '/app/ism-atomic', 'ism-complete-map': '/app/ism-complete-map', 'solas-control': '/app/solas-control', 'solas-chapters': '/app/solas-chapters', 'stcw-control': '/app/stcw-control', 'mlc-control': '/app/mlc-control', 'marpol-control': '/app/marpol-control', 'regulatory-corpus': '/app/regulatory-corpus', 'regulatory-schema': '/app/regulatory-schema', 'regulatory-change-register': '/app/regulatory-change-register', 'regulatory-versioning': '/app/regulatory-versioning', 'regulatory-impact': '/app/regulatory-impact', 'regulatory-change-radar': '/app/regulatory-change-radar',
  'why-engine': '/app/why-engine', 'emission-applicability': '/app/emission-applicability', 'emissions': '/app/emissions', 'emission-factors': '/app/emission-factors', 'appraisal-templates': '/app/appraisal-templates', 'crew-appraisals': '/app/crew-appraisals', 'my-profile': '/app/my-profile', 'self-service-reviews': '/app/self-service-reviews', 'risk-starters': '/app/risk-starters', 'master-sms-review': '/app/master-sms-review', 'operational-control-library': '/app/operational-control-library', 'verification-gates': '/app/verification-gates', 'applicability-rule-builder': '/app/applicability-rule-builder',
  'command-center': '/app/command-center', 'production-home': '/app/production-home', 'command-bridge': '/app/command-bridge', 'fleet-dashboard': '/app/fleet-dashboard', 'vessel-dashboard': '/app/vessel-dashboard', 'master-dashboard': '/app/master-dashboard', 'dpa-dashboard': '/app/dpa-dashboard', 'chief-engineer-dashboard': '/app/chief-engineer-dashboard', 'chief-officer-dashboard': '/app/chief-officer-dashboard', 'crew-dashboard': '/app/crew-dashboard', 'auditor-dashboard': '/app/auditor-dashboard', 'admin-dashboard': '/app/admin-dashboard',
  'my-vessel': '/app/my-vessel', 'tug-workspace': '/app/tug-workspace', 'operations-workspace': '/app/operations-workspace',
  'ship-operations': '/app/ship-operations', 'vessel-type-hub': '/app/vessel-type-hub', 'tanker-workspace': '/app/tanker-workspace',
  'oil-tanker-workspace': '/app/oil-tanker-workspace', 'chemical-tanker-workspace': '/app/chemical-tanker-workspace', 'gas-tanker-workspace': '/app/gas-tanker-workspace',
  'cargo-applicability': '/app/cargo-applicability', 'imdg-control': '/app/imdg-control', 'bulk-cargo-readiness': '/app/bulk-cargo-readiness', 'dangerous-goods-response': '/app/dangerous-goods-response',
  'bulk-workspace': '/app/bulk-workspace', 'container-workspace': '/app/container-workspace', 'special-ship-profile': '/app/special-ship-profile',
  'voyage-live': '/app/voyage-live', 'arrival-readiness': '/app/arrival-readiness', 'environmental-ops': '/app/environmental-ops',
  'colreg-navigation': '/app/colreg-navigation', 'watch-handover': '/app/watch-handover',
  'controlled-knowledge': '/app/controlled-knowledge', 'evidence-quality': '/app/evidence-quality', 'integration-hub': '/app/integration-hub', 'connector-catalog': '/app/connector-catalog', 'integration-mapping': '/app/integration-mapping', 'workflow-engine': '/app/workflow-engine', 'integration-events': '/app/integration-events', 'decision-center': '/app/decision-center', 'mobile-operations': '/app/mobile-operations', 'recommendation-inbox': '/app/recommendation-inbox', 'safety-digital-twin': '/app/safety-digital-twin', 'future-regulation-sandbox': '/app/future-regulation-sandbox', 'regulatory-ai-governance': '/app/regulatory-ai-governance', 'recognition-review': '/app/recognition-review', 'reward-and-incentive': '/app/reward-and-incentive', 'idea-inbox': '/app/idea-inbox', 'idea-new': '/app/idea-new', 'idea-evaluation': '/app/idea-evaluation', 'idea-benefit': '/app/idea-benefit', 'idea-history': '/app/idea-history', 'risk-register': '/app/risk-register', 'risk-periodic-review': '/app/risk-periodic-review', 'risk-control-matrix': '/app/risk-control-matrix', 'action-plan': '/app/action-plan', 'safety-register': '/app/safety-register', 'safety-culture-pulse': '/app/safety-culture-pulse', 'customer-value': '/app/customer-value', 'poseidon-copilot': '/app/poseidon-copilot', 'mobile-task-center': '/app/mobile-task-center', 'seafarer-welfare': '/app/seafarer-welfare', 'confidential-reporting': '/app/confidential-reporting', 'qr-asset-scan': '/app/qr-asset-scan', 'crew-competence': '/app/crew-competence', 'management-review': '/app/management-review', 'management-governance': '/app/management-governance', 'pilot-mode': '/app/pilot-mode', 'production-readiness': '/app/production-readiness', 'cyber-incident': '/app/cyber-incident', 'cyber-control': '/app/cyber-control', 'cyber-readiness': '/app/cyber-readiness', 'cyber-readiness-dashboard': '/app/cyber-readiness-dashboard', 'digital-assets': '/app/digital-assets', 'cyber-resilience': '/app/cyber-resilience',
  'psc-readiness-2026': '/app/psc-readiness-2026', 'statutory-readiness': '/app/statutory-readiness', 'cert-document-register': '/app/cert-document-register', 'inspection-memory': '/app/inspection-memory', 'assurance-review': '/app/assurance-review', 'auditor-mode': '/app/auditor-mode', 'ism-certification': '/app/ism-certification', 'mlc-certification': '/app/mlc-certification', 'isps-security': '/app/isps-security', 'bwm-compliance': '/app/bwm-compliance', 'loadline-control': '/app/loadline-control', 'environmental-records': '/app/environmental-records',
  'ptw-center': '/app/ptw-center', 'safety-inbox': '/app/safety-inbox', 'safety-workspace': '/app/safety-workspace', 'safety-command': '/app/safety-command', 'dpa-bridge': '/app/dpa-bridge', 'masters-command': '/app/masters-command', 'management-of-change': '/app/management-of-change', 'emergency-readiness': '/app/emergency-readiness', 'safety-barrier-health': '/app/safety-barrier-health', 'safety-intelligence': '/app/safety-intelligence', 'safety-performance': '/app/safety-performance', 'fleet-control-tower': '/app/fleet-control-tower', 'fleet-risk-clusters': '/app/fleet-risk-clusters', 'fleet-learning': '/app/fleet-learning', 'my-safety-impact': '/app/my-safety-impact',
  'technical-workspace': '/app/technical-workspace', 'asset-reliability': '/app/asset-reliability', 'job-pool': '/app/job-pool', 'maintenance-history': '/app/maintenance-history', 'running-hours-meter': '/app/running-hours-meter', 'condition-monitoring': '/app/condition-monitoring', 'reliability-analytics': '/app/reliability-analytics', 'spare-parts-catalog': '/app/spare-parts-catalog', 'inventory-stock': '/app/inventory-stock', 'supplier-order-tracking': '/app/supplier-order-tracking', 'competency-pool': '/app/competency-pool', 'competency-management': '/app/competency-management', 'watchkeeping': '/app/watchkeeping', 'emergency-role-readiness': '/app/emergency-role-readiness', 'crew-eligibility': '/app/crew-eligibility', 'crew-rotation-planner': '/app/crew-rotation-planner', 'ocimf-crew-matrix': '/app/ocimf-crew-matrix', 'fatigue-intelligence': '/app/fatigue-intelligence', 'people-workspace': '/app/people-workspace', 'position-definitions': '/app/position-definitions', 'training-plan': '/app/training-plan', 'crew-qualification-review': '/app/crew-qualification-review', 'crew-hr-dashboard': '/app/crew-hr-dashboard', 'crew-assignments': '/app/crew-assignments', 'executive-dashboard': '/app/executive-dashboard', 'analytics-reports': '/app/analytics-reports', 'metric-catalog': '/app/metric-catalog', 'operational-downtime': '/app/operational-downtime', 'risk-assessment': '/app/risk-assessment', 'pms-command-center': '/app/pms-command-center', 'role-uat': '/app/role-uat', 'pilot-gate': '/app/pilot-gate', 'pilot-program': '/app/pilot-program', 'user-admin': '/app/user-admin', 'account': '/app/account', 'identity-admin': '/app/identity-admin', 'platform-admin': '/app/platform-admin', 'tenant-configuration': '/app/tenant-configuration', 'system-lookups': '/app/system-lookups', 'system-branding': '/app/system-branding', 'report-builder': '/app/report-builder', 'permission-matrix': '/app/permission-matrix', 'departure-signoff': '/app/departure-signoff', 'regulatory-review': '/app/regulatory-review', 'service-engineer-report': '/app/service-engineer-report', 'voice-event-draft': '/app/voice-event-draft', 'document-compare': '/app/document-compare', 'risk-template-library': '/app/risk-template-library', 'critical-spares': '/app/critical-spares', 'high-risk-work': '/app/high-risk-work', 'safety-events': '/app/safety-events', 'data-trust-center': '/app/data-trust-center', 'industry-assurance': '/app/industry-assurance', 'towage-plan': '/app/towage-plan', 'towage-risk-briefing': '/app/towage-risk-briefing', 'towage-execution': '/app/towage-execution', 'tug-daily-log': '/app/tug-daily-log', 'tug-operation-history': '/app/tug-operation-history', 'tug-operations-offline': '/app/tug-operations-offline', 'tug-demo-journey': '/app/tug-demo-journey', 'drydock-planning': '/app/drydock-planning', 'work-order-center': '/app/work-order-center', defects: '/app/defects', 'fuel-bunker-log': '/app/fuel-bunker-log', 'port-activity-sof': '/app/port-activity-sof', 'certificate-command-center': '/app/certificate-command-center', 'renewal-workflow': '/app/renewal-workflow', 'pre-survey-checklist': '/app/pre-survey-checklist', 'survey-planner': '/app/survey-planner', 'noon-report': '/app/noon-report', 'deck-daily-log': '/app/deck-daily-log', 'engine-daily-log': '/app/engine-daily-log', today: '/app/today', fleet: '/app/fleet', companies: '/app/companies',
  sources: '/app/sources', 'vessel-registry': '/app/vessel-registry', 'fleet-groups': '/app/fleet-groups', 'vessel-types': '/app/vessel-types', 'part-catalog': '/app/part-catalog', 'training-types': '/app/training-types', 'due-notices': '/app/due-notices', 'equipment-types': '/app/equipment-types', 'supplier-master': '/app/supplier-master', 'stock-ledger': '/app/stock-ledger', 'stock-locations': '/app/stock-locations', 'purchase-requisitions': '/app/purchase-requisitions', 'purchase-rfqs': '/app/purchase-rfqs', 'purchase-orders': '/app/purchase-orders', 'purchase-approval-limits': '/app/purchase-approval-limits', 'finance-budgets': '/app/finance-budgets', 'finance-invoices': '/app/finance-invoices', 'supplier-portal-links': '/app/supplier-portal-links', 'finance-settings': '/app/finance-settings', payroll: '/app/payroll', 'payroll-expenses': '/app/payroll-expenses', 'payroll-allotments': '/app/payroll-allotments', 'wage-scales': '/app/wage-scales', 'setup-checklist': '/app/setup-checklist', ports: '/app/ports', suppliers: '/app/suppliers', 'ptw-work-types': '/app/ptw-work-types', 'required-certificates': '/app/required-certificates', requirements: '/app/requirements', audit: '/app/audit', 'audit-ready': '/app/audit-ready',
  'tug-command': '/app/tug-command', 'tug-job-board': '/app/tug-job-board', 'tug-job-intake': '/app/tug-job-intake', 'tug-assignment': '/app/tug-assignment', 'tug-readiness': '/app/tug-readiness', 'tug-equipment-readiness': '/app/tug-equipment-readiness', 'tug-crew-readiness': '/app/tug-crew-readiness', 'system-health': '/app/system-health', 'notification-escalation': '/app/notification-escalation', 'offline-conflict-center': '/app/offline-conflict-center', 'offline-policy-settings': '/app/offline-policy-settings' }
export function decodeEnterpriseNavigation(value: unknown): { destinations: EnterpriseDestination[]; canSearch: boolean; landing: string | null } {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new ApiError(502, 'invalid_navigation')
  const v = value as Record<string, unknown>
  // DEV-022: closed shape. An extra member (for example a hidden count) is a contract breach, not ignored.
  // UAT5: `landing` (the role default page) is the only optional member; any other extra member still breaks the contract.
  const size = Object.hasOwn(v, 'landing') ? 4 : 3
  if (Object.keys(v).length !== size || !Array.isArray(v.destinations) || v.destinations.length > Object.keys(destinations).length || typeof v.canSearch !== 'boolean' || typeof v.canWriteRegulatory !== 'boolean') throw new ApiError(502, 'invalid_navigation')
  const result: EnterpriseDestination[] = []
  for (const item of v.destinations) {
    if (!item || typeof item !== 'object' || Array.isArray(item) || Object.keys(item).length !== 2 || typeof item.key !== 'string' ||
      !Object.hasOwn(destinations, item.key) || item.href !== destinations[item.key] || result.some(d => d.key === item.key)) throw new ApiError(502, 'invalid_navigation')
    result.push({ key: item.key, href: item.href })
  }
  // The landing key must be one of the destinations of this same answer; the client turns it into that destination's address.
  const landing = v.landing ?? null
  if (landing !== null && (typeof landing !== 'string' || !result.some(d => d.key === landing))) throw new ApiError(502, 'invalid_navigation')
  return { destinations: result, canSearch: v.canSearch, landing: landing === null ? null : result.find(d => d.key === landing)!.href }
}

// UAT5 role landing: true while this page load started at the bare /app address and the user has not moved on. The default
// redirect of /app (companies or fleet list) may run first, so those two list addresses still count as "at the root".
let rootEntry = typeof window !== 'undefined' && /^\/app\/?$/.test(window.location.pathname)
/** Test hook: set whether this page load started at /app. */
export function setRootEntry(value: boolean) { rootEntry = value }
/** Consumes the root-entry flag: true once, only while the address is still /app or its default list redirect. */
export function takeRootEntry(): boolean {
  if (!rootEntry) return false
  rootEntry = false
  return /^\/app(?:\/(?:companies|fleet))?\/?$/.test(window.location.pathname)
}

// PO 06.12: the last menu this tab received, by owner, so a page opened in place shows the same menu at once instead of
// an empty rail that fills again. Display only: links grant nothing (every API still authorizes), the live projection
// replaces it as soon as it answers, and search stays 'pending' until then.
let remembered: { owner: string; destinations: EnterpriseDestination[]; canSearch: boolean; landing: string | null } | null = null
const ownerOf = (session: Session) => `${session.tenantId ?? ''}:${session.actorId ?? ''}`
/** Test hook: forget the remembered menu. */
export function forgetRememberedNavigation() { remembered = null }

export function useEnterpriseNavigation(session: Session | null) {
  const epoch = useWorkspaceRevalidation()
  const [attempt, retry] = useState(0)
  const [state, setState] = useState<{ owner: Session; epoch: number; attempt: number; destinations: EnterpriseDestination[]; canSearch: boolean; landing: string | null; failed?: boolean } | null>(null)
  useEffect(() => {
    if (!session?.authenticated || !session.canRead) return
    const controller = new AbortController(); let active = true
    const timer = setTimeout(() => controller.abort(), 10000)
    request<unknown>('workspace', controller.signal).then(decodeEnterpriseNavigation).then(value => {
      if (active) { remembered = { owner: ownerOf(session), ...value }; setState({ owner: session, epoch, attempt, ...value }) }
    }).catch(() => { if (active) setState({ owner: session, epoch, attempt, destinations: [], canSearch: false, landing: null, failed: true }) })
    return () => { active = false; controller.abort(); clearTimeout(timer) }
  }, [session, epoch, attempt])
  const current = state?.owner === session && state.epoch === epoch && state.attempt === attempt ? state : null
  const stale = !current && remembered && (session === null || (session.authenticated && session.canRead && ownerOf(session) === remembered.owner)) ? remembered : null
  return { destinations: current?.destinations ?? stale?.destinations ?? [], canSearch: current?.canSearch ?? stale?.canSearch ?? false, stale: !!stale,
    /** Address of the role default page from the live answer only (never from a remembered menu). */
    landing: current && !current.failed ? current.landing : null,
    /** The same role default page, also from the remembered menu: it only orders the dashboard row (no jump between pages). */
    roleHome: current && !current.failed ? current.landing : stale?.landing ?? null,
    searchGrant: current?.canSearch && !current.failed ? current : null,
    epoch, loading: !!session?.authenticated && session.canRead && !current, failed: current?.failed ?? false, retry: () => retry(n => n + 1) }
}

/** Every navigation destination key the client contract accepts (USER-GUIDE-01 help coverage guard). */
export const enterpriseDestinationKeys: readonly string[] = Object.freeze(Object.keys(destinations))
