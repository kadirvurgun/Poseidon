import { useEffect, useState } from 'react'
import { ApiError, request } from './api'
import type { Session } from './directory-contract'
import { useWorkspaceRevalidation } from './use-workspace-revalidation'

export type EnterpriseDestination = { key: string; href: string }
const destinations: Record<string, string> = { 'regulatory-library': '/app/regulatory-library', 'compliance-workspace': '/app/compliance-workspace', 'regulatory-control': '/app/regulatory-control', 'unified-regulatory': '/app/unified-regulatory', 'regulatory-coverage-matrix': '/app/regulatory-coverage-matrix', 'requirement-master': '/app/requirement-master', 'regulatory-trace': '/app/regulatory-trace', applicability: '/app/applicability', 'regulatory-source-governance': '/app/regulatory-source-governance', 'ism-requirements': '/app/ism-requirements', 'ism-atomic': '/app/ism-atomic', 'ism-complete-map': '/app/ism-complete-map', 'solas-control': '/app/solas-control', 'solas-chapters': '/app/solas-chapters', 'stcw-control': '/app/stcw-control', 'mlc-control': '/app/mlc-control', 'marpol-control': '/app/marpol-control', 'regulatory-corpus': '/app/regulatory-corpus', 'regulatory-schema': '/app/regulatory-schema', 'regulatory-change-register': '/app/regulatory-change-register', 'regulatory-versioning': '/app/regulatory-versioning', 'regulatory-impact': '/app/regulatory-impact', 'regulatory-change-radar': '/app/regulatory-change-radar',
  'why-engine': '/app/why-engine', 'operational-control-library': '/app/operational-control-library', 'verification-gates': '/app/verification-gates', 'applicability-rule-builder': '/app/applicability-rule-builder',
  'command-center': '/app/command-center', 'production-home': '/app/production-home', 'command-bridge': '/app/command-bridge', 'fleet-dashboard': '/app/fleet-dashboard', 'vessel-dashboard': '/app/vessel-dashboard', 'master-dashboard': '/app/master-dashboard', 'dpa-dashboard': '/app/dpa-dashboard', 'chief-engineer-dashboard': '/app/chief-engineer-dashboard', 'chief-officer-dashboard': '/app/chief-officer-dashboard', 'crew-dashboard': '/app/crew-dashboard', 'auditor-dashboard': '/app/auditor-dashboard', 'admin-dashboard': '/app/admin-dashboard',
  'my-vessel': '/app/my-vessel', 'tug-workspace': '/app/tug-workspace', 'operations-workspace': '/app/operations-workspace',
  'ship-operations': '/app/ship-operations', 'vessel-type-hub': '/app/vessel-type-hub', 'tanker-workspace': '/app/tanker-workspace',
  'oil-tanker-workspace': '/app/oil-tanker-workspace', 'chemical-tanker-workspace': '/app/chemical-tanker-workspace', 'gas-tanker-workspace': '/app/gas-tanker-workspace',
  'bulk-workspace': '/app/bulk-workspace', 'container-workspace': '/app/container-workspace', 'special-ship-profile': '/app/special-ship-profile',
  'voyage-live': '/app/voyage-live', 'arrival-readiness': '/app/arrival-readiness', 'environmental-ops': '/app/environmental-ops',
  'colreg-navigation': '/app/colreg-navigation', 'watch-handover': '/app/watch-handover',
  'controlled-knowledge': '/app/controlled-knowledge', 'evidence-quality': '/app/evidence-quality', 'integration-hub': '/app/integration-hub', 'decision-center': '/app/decision-center', 'mobile-operations': '/app/mobile-operations', 'mobile-task-center': '/app/mobile-task-center', 'seafarer-welfare': '/app/seafarer-welfare', 'confidential-reporting': '/app/confidential-reporting', 'qr-asset-scan': '/app/qr-asset-scan', 'crew-competence': '/app/crew-competence', 'management-review': '/app/management-review', 'management-governance': '/app/management-governance', 'pilot-mode': '/app/pilot-mode', 'production-readiness': '/app/production-readiness', 'cyber-incident': '/app/cyber-incident',
  'psc-readiness-2026': '/app/psc-readiness-2026', 'statutory-readiness': '/app/statutory-readiness', 'cert-document-register': '/app/cert-document-register', 'inspection-memory': '/app/inspection-memory', 'assurance-review': '/app/assurance-review', 'auditor-mode': '/app/auditor-mode', 'ism-certification': '/app/ism-certification', 'mlc-certification': '/app/mlc-certification', 'isps-security': '/app/isps-security', 'bwm-compliance': '/app/bwm-compliance', 'loadline-control': '/app/loadline-control', 'environmental-records': '/app/environmental-records',
  'safety-inbox': '/app/safety-inbox', 'safety-workspace': '/app/safety-workspace', 'safety-command': '/app/safety-command', 'dpa-bridge': '/app/dpa-bridge', 'masters-command': '/app/masters-command', 'management-of-change': '/app/management-of-change', 'emergency-readiness': '/app/emergency-readiness', 'safety-barrier-health': '/app/safety-barrier-health', 'safety-intelligence': '/app/safety-intelligence', 'safety-performance': '/app/safety-performance', 'fleet-control-tower': '/app/fleet-control-tower', 'fleet-risk-clusters': '/app/fleet-risk-clusters', 'fleet-learning': '/app/fleet-learning', 'my-safety-impact': '/app/my-safety-impact',
  'technical-workspace': '/app/technical-workspace', 'asset-reliability': '/app/asset-reliability', 'job-pool': '/app/job-pool', 'maintenance-history': '/app/maintenance-history', 'running-hours-meter': '/app/running-hours-meter', 'condition-monitoring': '/app/condition-monitoring', 'reliability-analytics': '/app/reliability-analytics', 'spare-parts-catalog': '/app/spare-parts-catalog', 'inventory-stock': '/app/inventory-stock', 'supplier-order-tracking': '/app/supplier-order-tracking', 'competency-pool': '/app/competency-pool', 'competency-management': '/app/competency-management', 'watchkeeping': '/app/watchkeeping', 'emergency-role-readiness': '/app/emergency-role-readiness', 'crew-eligibility': '/app/crew-eligibility', 'crew-rotation-planner': '/app/crew-rotation-planner', 'ocimf-crew-matrix': '/app/ocimf-crew-matrix', 'fatigue-intelligence': '/app/fatigue-intelligence', 'people-workspace': '/app/people-workspace', 'crew-assignments': '/app/crew-assignments', 'executive-dashboard': '/app/executive-dashboard', 'analytics-reports': '/app/analytics-reports', 'metric-catalog': '/app/metric-catalog', 'operational-downtime': '/app/operational-downtime', 'risk-assessment': '/app/risk-assessment', 'pms-command-center': '/app/pms-command-center', 'role-uat': '/app/role-uat', 'pilot-gate': '/app/pilot-gate', 'pilot-program': '/app/pilot-program', 'user-admin': '/app/user-admin', 'tenant-configuration': '/app/tenant-configuration', 'departure-signoff': '/app/departure-signoff', 'regulatory-review': '/app/regulatory-review', 'service-engineer-report': '/app/service-engineer-report', 'voice-event-draft': '/app/voice-event-draft', 'document-compare': '/app/document-compare', 'risk-template-library': '/app/risk-template-library', 'critical-spares': '/app/critical-spares', 'high-risk-work': '/app/high-risk-work', 'safety-events': '/app/safety-events', 'data-trust-center': '/app/data-trust-center', 'industry-assurance': '/app/industry-assurance', 'towage-plan': '/app/towage-plan', 'towage-risk-briefing': '/app/towage-risk-briefing', 'towage-execution': '/app/towage-execution', 'tug-daily-log': '/app/tug-daily-log', 'tug-operation-history': '/app/tug-operation-history', 'tug-operations-offline': '/app/tug-operations-offline', 'tug-demo-journey': '/app/tug-demo-journey', 'drydock-planning': '/app/drydock-planning', 'work-order-center': '/app/work-order-center', defects: '/app/defects', 'fuel-bunker-log': '/app/fuel-bunker-log', 'port-activity-sof': '/app/port-activity-sof', 'certificate-command-center': '/app/certificate-command-center', 'renewal-workflow': '/app/renewal-workflow', 'pre-survey-checklist': '/app/pre-survey-checklist', 'survey-planner': '/app/survey-planner', 'noon-report': '/app/noon-report', 'deck-daily-log': '/app/deck-daily-log', 'engine-daily-log': '/app/engine-daily-log', today: '/app/today', fleet: '/app/fleet', companies: '/app/companies',
  sources: '/app/sources', requirements: '/app/requirements', audit: '/app/audit', 'audit-ready': '/app/audit-ready',
  'tug-command': '/app/tug-command', 'tug-job-board': '/app/tug-job-board', 'tug-job-intake': '/app/tug-job-intake', 'tug-assignment': '/app/tug-assignment', 'tug-readiness': '/app/tug-readiness', 'tug-equipment-readiness': '/app/tug-equipment-readiness', 'tug-crew-readiness': '/app/tug-crew-readiness', 'system-health': '/app/system-health', 'notification-escalation': '/app/notification-escalation', 'offline-conflict-center': '/app/offline-conflict-center' }
export function decodeEnterpriseNavigation(value: unknown): { destinations: EnterpriseDestination[]; canSearch: boolean } {
  if (!value || typeof value !== 'object' || Array.isArray(value)) throw new ApiError(502, 'invalid_navigation')
  const v = value as Record<string, unknown>
  // DEV-022: closed shape. An extra member (for example a hidden count) is a contract breach, not ignored.
  if (Object.keys(v).length !== 3 || !Array.isArray(v.destinations) || v.destinations.length > Object.keys(destinations).length || typeof v.canSearch !== 'boolean' || typeof v.canWriteRegulatory !== 'boolean') throw new ApiError(502, 'invalid_navigation')
  const result: EnterpriseDestination[] = []
  for (const item of v.destinations) {
    if (!item || typeof item !== 'object' || Array.isArray(item) || Object.keys(item).length !== 2 || typeof item.key !== 'string' ||
      !Object.hasOwn(destinations, item.key) || item.href !== destinations[item.key] || result.some(d => d.key === item.key)) throw new ApiError(502, 'invalid_navigation')
    result.push({ key: item.key, href: item.href })
  }
  return { destinations: result, canSearch: v.canSearch }
}

export function useEnterpriseNavigation(session: Session | null) {
  const epoch = useWorkspaceRevalidation()
  const [attempt, retry] = useState(0)
  const [state, setState] = useState<{ owner: Session; epoch: number; attempt: number; destinations: EnterpriseDestination[]; canSearch: boolean; failed?: boolean } | null>(null)
  useEffect(() => {
    if (!session?.authenticated || !session.canRead) return
    const controller = new AbortController(); let active = true
    const timer = setTimeout(() => controller.abort(), 10000)
    request<unknown>('workspace', controller.signal).then(decodeEnterpriseNavigation).then(value => {
      if (active) setState({ owner: session, epoch, attempt, ...value })
    }).catch(() => { if (active) setState({ owner: session, epoch, attempt, destinations: [], canSearch: false, failed: true }) })
    return () => { active = false; controller.abort(); clearTimeout(timer) }
  }, [session, epoch, attempt])
  const current = state?.owner === session && state.epoch === epoch && state.attempt === attempt ? state : null
  return { destinations: current?.destinations ?? [], canSearch: current?.canSearch ?? false,
    searchGrant: current?.canSearch && !current.failed ? current : null,
    epoch, loading: !!session?.authenticated && session.canRead && !current, failed: current?.failed ?? false, retry: () => retry(n => n + 1) }
}

/** Every navigation destination key the client contract accepts (USER-GUIDE-01 help coverage guard). */
export const enterpriseDestinationKeys: readonly string[] = Object.freeze(Object.keys(destinations))
