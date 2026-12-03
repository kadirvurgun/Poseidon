// Sidebar sections of the enterprise navigation (presentation grouping only; it grants nothing).
// Pure data so that the offline user manual generator (USER-GUIDE-01 UG-4) groups page guides
// exactly as the sidebar does. `label` is the i18n message key of the section title.
export type EnterpriseSection = { key: string; label: string; keys: readonly string[] }

export const enterpriseSections: readonly EnterpriseSection[] = Object.freeze([
  { key: 'overview', label: 'pairs.m_5f50c36af429c54d', keys: ['today', 'executive-dashboard', 'fleet'] },
  { key: 'command', label: 'pairs.m_5c0a1d3e7b9f240d', keys: ['command-center', 'production-home', 'command-bridge', 'fleet-dashboard', 'vessel-dashboard', 'master-dashboard', 'dpa-dashboard', 'chief-engineer-dashboard', 'chief-officer-dashboard', 'crew-dashboard', 'auditor-dashboard', 'admin-dashboard'] },
  { key: 'analytics', label: 'pairs.m_7e51a0c3d9b84f13', keys: ['analytics-reports', 'metric-catalog'] },
  { key: 'operations', label: 'pairs.m_d045227afb1d4aaa', keys: ['noon-report', 'deck-daily-log', 'engine-daily-log', 'fuel-bunker-log', 'port-activity-sof', 'operational-downtime', 'departure-signoff'] },
  { key: 'technical', label: 'pairs.m_470cefc094dedfe3', keys: ['technical-workspace', 'asset-reliability', 'equipment', 'maintenance', 'pms-command-center', 'job-pool', 'running-hours-meter', 'condition-monitoring', 'maintenance-history', 'reliability-analytics', 'defects', 'service-engineer-report', 'work-order-center', 'critical-spares', 'spare-parts-catalog', 'inventory-stock', 'supplier-order-tracking', 'drydock-planning'] },
  { key: 'crew', label: 'pairs.m_a6f7eeadcb7b0ca5', keys: ['people-workspace', 'crew-assignments', 'crew', 'crew-certificates', 'crew-competence', 'safe-manning', 'competency-pool', 'competency-management', 'watchkeeping', 'emergency-role-readiness', 'crew-eligibility', 'crew-rotation-planner', 'ocimf-crew-matrix', 'fatigue-intelligence'] },
  { key: 'tug', label: 'pairs.m_8d10fb1a220cd756', keys: ['tug-command', 'tug-job-board', 'tug-job-intake', 'tug-assignment', 'tug-readiness', 'tug-equipment-readiness', 'tug-crew-readiness', 'towage-plan', 'towage-risk-briefing', 'towage-execution', 'tug-daily-log', 'tug-operation-history', 'tug-operations-offline', 'tug-demo-journey'] },
  { key: 'assurance', label: 'pairs.m_dda1fc9a101a6728', keys: ['risk-assessment', 'voice-event-draft', 'document-compare', 'role-uat', 'pilot-gate', 'pilot-program', 'risk-template-library', 'high-risk-work', 'safety-events', 'industry-assurance', 'data-trust-center', 'certificate-command-center', 'renewal-workflow', 'pre-survey-checklist', 'survey-planner', 'regulatory-review', 'sources', 'requirements', 'audit', 'audit-ready', 'import', 'data-reconciliation'] },
  { key: 'compliance', label: 'pairs.m_7c1d2e9a4b6f3018', keys: ['regulatory-library', 'compliance-workspace', 'regulatory-control', 'unified-regulatory', 'regulatory-coverage-matrix', 'requirement-master', 'regulatory-trace', 'applicability', 'regulatory-source-governance'] },
  { key: 'code-libraries', label: 'pairs.m_7c1d2e9a4b6f3019', keys: ['ism-requirements', 'ism-atomic', 'ism-complete-map', 'solas-control', 'solas-chapters', 'stcw-control', 'mlc-control', 'marpol-control'] },
  { key: 'regulatory-change', label: 'pairs.m_7c1d2e9a4b6f301a', keys: ['regulatory-corpus', 'regulatory-schema', 'regulatory-change-register', 'regulatory-versioning', 'regulatory-impact', 'regulatory-change-radar'] },
  { key: 'workspace', label: 'pairs.m_c3e5a55de61effb3', keys: ['companies', 'user-admin', 'tenant-configuration', 'system-health', 'notification-escalation', 'offline-conflict-center'] },
].map(section => Object.freeze({ ...section, keys: Object.freeze(section.keys) })))
