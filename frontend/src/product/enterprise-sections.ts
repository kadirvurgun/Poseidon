// Menu areas of the enterprise navigation (presentation grouping only; it grants nothing).
// DESIGN-D4 (Claude Design 05.12.2026, Main + EkranEslemesi): a rail of work areas, each with its own tab groups.
// Pure data so that the offline user manual generator (USER-GUIDE-01 UG-4) groups page guides exactly as the menu does.
// `label` is the i18n message key of the area or tab group title. Route keys, addresses and authorization are unchanged:
// the server still projects which destinations a caller may open, and an area or group is shown only with a visible child.
export type EnterpriseSectionGroup = { key: string; label: string; keys: readonly string[] }
export type EnterpriseSection = { key: string; label: string; keys: readonly string[]; groups: readonly EnterpriseSectionGroup[] }

type Area = { key: string; label: string; groups: [key: string, label: string, keys: string[]][] }
const areas: Area[] = [
  { key: 'today', label: 'pairs.m_14d5741b2e6e2585', groups: [
    ['today-home', 'pairs.m_d4a0000000000101', ['today', 'production-home', 'command-center', 'command-bridge', 'decision-center']],
    ['today-mine', 'pairs.m_d4a0000000000102', ['safety-inbox', 'mobile-task-center', 'mobile-operations', 'offline-conflict-center', 'my-safety-impact']],
    ['today-assistant', 'pairs.m_d4a0000000000103', ['recommendation-inbox', 'poseidon-copilot']],
  ] },
  { key: 'fleet', label: 'pairs.m_624c9bbf6ccfa3dd', groups: [
    ['fleet-vessels', 'pairs.m_d4a0000000000104', ['fleet', 'my-vessel', 'vessel-dashboard']],
    ['fleet-types', 'pairs.m_5c0a1d3e7b9f2505', ['vessel-type-hub', 'tanker-workspace', 'oil-tanker-workspace', 'chemical-tanker-workspace', 'gas-tanker-workspace', 'bulk-workspace', 'container-workspace', 'special-ship-profile']],
  ] },
  { key: 'operations', label: 'pairs.m_d4a0000000000003', groups: [
    ['ops-voyage', 'pairs.m_d4a0000000000106', ['operations-workspace', 'voyage-live', 'arrival-readiness', 'departure-signoff']],
    ['ops-logs', 'pairs.m_d4a0000000000107', ['ship-operations', 'noon-report', 'deck-daily-log', 'engine-daily-log', 'colreg-navigation', 'watch-handover']],
    ['ops-port', 'pairs.m_d4a0000000000108', ['fuel-bunker-log', 'port-activity-sof', 'environmental-ops', 'operational-downtime']],
    ['ops-cargo', 'pairs.m_d4a0000000000109', ['cargo-applicability', 'imdg-control', 'bulk-cargo-readiness']],
    ['ops-tug', 'pairs.m_d4a0000000000110', ['tug-workspace', 'tug-command', 'tug-job-board', 'tug-job-intake', 'tug-assignment', 'tug-readiness', 'tug-equipment-readiness', 'tug-crew-readiness', 'towage-plan', 'towage-risk-briefing', 'towage-execution', 'tug-daily-log', 'tug-operation-history', 'tug-operations-offline']],
  ] },
  { key: 'safety', label: 'pairs.m_d4a0000000000004', groups: [
    ['safety-records', 'pairs.m_d4a0000000000111', ['safety-workspace', 'safety-events', 'confidential-reporting', 'voice-event-draft', 'action-plan', 'safety-digital-twin']],
    ['safety-risk', 'pairs.m_d4a0000000000112', ['ptw-center', 'high-risk-work', 'risk-assessment', 'risk-template-library', 'risk-register', 'risk-periodic-review', 'risk-control-matrix']],
    ['safety-change', 'pairs.m_d4a0000000000113', ['management-of-change', 'idea-inbox', 'idea-new', 'idea-evaluation', 'idea-benefit', 'idea-history', 'recognition-review', 'reward-and-incentive']],
    ['safety-barriers', 'pairs.m_d4a0000000000114', ['safety-barrier-health', 'safety-culture-pulse', 'emergency-readiness', 'dangerous-goods-response']],
  ] },
  { key: 'technical', label: 'pairs.m_3c3c7be095bfceaa', groups: [
    ['tech-maintenance', 'pairs.m_d4a0000000000115', ['technical-workspace', 'pms-command-center', 'maintenance', 'job-pool', 'maintenance-history', 'work-order-center', 'defects', 'service-engineer-report', 'drydock-planning']],
    ['tech-equipment', 'pairs.m_d4a0000000000116', ['equipment', 'asset-reliability', 'qr-asset-scan', 'running-hours-meter', 'condition-monitoring', 'reliability-analytics']],
    ['tech-stock', 'pairs.m_d4a0000000000117', ['critical-spares', 'spare-parts-catalog', 'inventory-stock', 'supplier-order-tracking']],
  ] },
  { key: 'people', label: 'pairs.m_d4a0000000000006', groups: [
    ['people-records', 'pairs.m_d4a0000000000118', ['crew-hr-dashboard', 'people-workspace', 'position-definitions', 'crew', 'crew-assignments', 'crew-rotation-planner', 'crew-certificates']],
    ['people-competence', 'pairs.m_d4a0000000000119', ['competency-pool', 'competency-management', 'crew-competence', 'training-position-matrix', 'training-plan', 'crew-qualification-review', 'ocimf-crew-matrix']],
    ['people-fitness', 'pairs.m_d4a0000000000120', ['crew-eligibility', 'safe-manning', 'emergency-role-readiness']],
    ['people-rest', 'pairs.m_d4a0000000000121', ['watchkeeping', 'fatigue-intelligence', 'seafarer-welfare']],
  ] },
  { key: 'compliance', label: 'pairs.m_d4a0000000000007', groups: [
    ['comp-certificates', 'pairs.m_d4a0000000000122', ['certificate-command-center', 'renewal-workflow', 'pre-survey-checklist', 'survey-planner', 'cert-document-register', 'statutory-readiness', 'psc-readiness-2026', 'ism-certification', 'mlc-certification', 'isps-security']],
    ['comp-records', 'pairs.m_d4a0000000000123', ['bwm-compliance', 'loadline-control', 'environmental-records']],
    ['comp-regulation', 'pairs.m_d4a0000000000124', ['regulatory-library', 'compliance-workspace', 'regulatory-control', 'unified-regulatory', 'regulatory-coverage-matrix', 'requirement-master', 'regulatory-trace', 'sources', 'requirements', 'regulatory-review', 'regulatory-source-governance', 'future-regulation-sandbox']],
    ['comp-applicability', 'pairs.m_d4a0000000000125', ['applicability', 'why-engine', 'verification-gates', 'applicability-rule-builder', 'regulatory-schema', 'regulatory-ai-governance']],
    ['comp-controls', 'pairs.m_d4a0000000000126', ['operational-control-library', 'ism-requirements', 'ism-atomic', 'ism-complete-map', 'solas-control', 'solas-chapters', 'stcw-control', 'mlc-control', 'marpol-control']],
    ['comp-change', 'pairs.m_d4a0000000000127', ['regulatory-corpus', 'regulatory-change-register', 'regulatory-versioning', 'regulatory-impact', 'regulatory-change-radar']],
    ['comp-audit', 'pairs.m_d4a0000000000128', ['audit-ready', 'inspection-memory', 'assurance-review', 'auditor-mode', 'industry-assurance', 'controlled-knowledge', 'evidence-quality', 'data-trust-center', 'document-compare']],
    ['comp-cyber', 'pairs.m_d4a0000000000129', ['cyber-readiness', 'cyber-control', 'cyber-incident']],
    ['comp-management', 'pairs.m_d4a0000000000130', ['management-review', 'management-governance']],
  ] },
  { key: 'dashboards', label: 'pairs.m_d4a0000000000008', groups: [
    ['dash-roles', 'pairs.m_d4a0000000000131', ['executive-dashboard', 'fleet-dashboard', 'master-dashboard', 'dpa-dashboard', 'chief-engineer-dashboard', 'chief-officer-dashboard', 'crew-dashboard', 'auditor-dashboard', 'admin-dashboard', 'safety-command', 'dpa-bridge', 'masters-command']],
    ['dash-safety', 'pairs.m_d4a0000000000132', ['safety-intelligence', 'safety-performance', 'fleet-control-tower', 'fleet-risk-clusters', 'fleet-learning', 'cyber-readiness-dashboard']],
  ] },
  { key: 'reports', label: 'pairs.m_7e51a0c3d9b84f11', groups: [
    ['reports-library', 'pairs.m_d4a0000000000133', ['analytics-reports', 'report-builder', 'metric-catalog']],
  ] },
  // Menu plan item 6: the settings area sits at the foot of the rail and is shown only with a granted settings page.
  { key: 'settings', label: 'pairs.m_d4a0000000000010', groups: [
    ['set-access', 'pairs.m_d4a0000000000134', ['companies', 'user-admin', 'permission-matrix']],
    ['set-parameters', 'pairs.m_d4a0000000000135', ['tenant-configuration', 'system-lookups', 'system-branding']],
    ['set-integration', 'pairs.m_d4a0000000000136', ['integration-hub', 'connector-catalog', 'integration-mapping', 'integration-events', 'import', 'data-reconciliation']],
    ['set-system', 'pairs.m_d4a0000000000137', ['workflow-engine', 'notification-escalation', 'system-health', 'production-readiness', 'audit']],
  ] },
  // PO-UAT U-22: UAT records, pilot screens, measured value and demo journeys are project screens, never product menu
  // items. The server shows them only to a separately granted project role (infra/uat 'proje' profile); they sit last.
  { key: 'project', label: 'pairs.m_d4a0000000000011', groups: [
    ['project-screens', 'pairs.m_9a0c1205a0000001', ['role-uat', 'pilot-gate', 'pilot-program', 'pilot-mode', 'customer-value', 'tug-demo-journey']],
  ] },
]

export const enterpriseSections: readonly EnterpriseSection[] = Object.freeze(areas.map(area => {
  const groups = Object.freeze(area.groups.map(([key, label, keys]) => Object.freeze({ key, label, keys: Object.freeze([...keys]) })))
  return Object.freeze({ key: area.key, label: area.label, groups, keys: Object.freeze(groups.flatMap(group => group.keys)) })
}))

/** Area keys pinned to the foot of the rail (menu plan item 6). */
export const footerSectionKeys: readonly string[] = Object.freeze(['settings', 'project'])

/** The area and tab group of a destination key, or null when the key is not placed in the menu. */
export function sectionOf(key: string): { section: EnterpriseSection; group: EnterpriseSectionGroup } | null {
  for (const section of enterpriseSections) {
    const group = section.groups.find(candidate => candidate.keys.includes(key))
    if (group) return { section, group }
  }
  return null
}
