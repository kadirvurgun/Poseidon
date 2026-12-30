import { SettingsHub } from './SettingsNav'
import { useCallback, useState, type FormEvent, type ReactNode } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy, localizedLabel, localizedText, localizedTuple } from '../i18n/messages'
import type { Indicator } from './analytics-api'
import { AnalyticsShell, fill, metricText, useAnalyticsLocation, word, type AnalyticsCopy } from './AnalyticsShell'
import { readCommandDashboard, readCommandRoute, sectionGroups, commandScopes, type CommandDashboard, type CommandRow, type CommandScreenId, type CommandSection } from './command-dashboard-api'
import { RENEWAL_STATES } from './CertificateRenewalWorkflowPanel'
import { planningCopy } from './crew-planning-shared'
import { declarationLabels } from './certificate-metadata'
import { CopilotPanel, CustomerValuePanel, SafetyCulturePanel } from './KnowledgePanels'
import { CopilotChatPage } from './CopilotChat'
import { cargoSection, CargoRecordsPanel, cargoWord } from './CargoRecordsPanel'
import { ruleCopyOf, RuleLine, rulesHref } from './CompanyRuleParts'
import { CyberRecordsPanel, cyberSections, cyberWord } from './CyberRecordsPanel'
import { shipSections, ShipRecordsPanel, shipWord, ShipBookPanel, ShipRecordPanel, screenKinds } from './ShipRecordsPanel'
import { isBook } from './ship-records-api'
import { ScreenGrid, VoyageGrid } from './OperationRecordGrids'
import { ContextLine, shortNotice, VesselFilter, type PageContext } from './ContextLine'
import { CyberCaseFleet, CyberControlFleet, DocumentFleet } from './PeopleFleetGrids'
import { isRecordScreen, recordHref, recordListHref, type RecordNav, type RecordRoute } from './operation-record-route'
import { dailyFields, type DailyKind } from './daily-report-fields'
import { dailyOptionLabel } from './DailyReportFields'
import { downtimeCodeLabel, downtimeFieldInfo } from './downtime-fields'
import { Breakdown, indicatorHref, Tile } from './ExecutiveDashboardWorkspace'
import { EnterpriseField } from './EnterprisePatterns'
import { profileFields } from './profile-contract'
import { surveyCopy } from './PreSurveyChecklistPanel'
import { shipOpsOptionLabel } from './ship-operation-copy'
import { shipOpsFields } from './ship-operation-fields'
import { ownSection, VoyageRecordsPanel, voyageCopy, voyageFact, voyageWord, type RecordScreen } from './VoyageRecordsPanel'
import { lensLabels } from './workspace-lens-api'
import { runErrorText } from './integration-definition-view'
import { subjectName, workflowCopyOf } from './workflow-view'
import { searchWorkspace, type SearchItem } from './workspace-search-api'
import { DateTimeText } from '../components/DateTimeText'
import { CodeLabel, SystemValue } from '../components/CodeLabel'
import { AboutNote, EntityGrid, useGridQueryState, type GridColumn } from '../components/patterns'
import { codeLabel, codeWord, looksLikeCode } from '../lib/code-label'
import { ListGrid, occurring } from './ListGrid'
import { presentText } from '../lib/present-value'
import { positionLabel } from '../lib/position-label'
import { EntityCard, type EntityFact } from '../components/cards/entity-card'
import type { AnalyticsVessel } from './analytics-api'
import { HeroTaskCard } from '../components/cards/hero-task-card'
import { TaskQueue, kindTile, type QueueItem } from '../components/cards/task-queue'
import { cardsCopy, monogram } from '../components/cards/cards-copy'
import type { BadgeTone } from '../components/ui/badge'
import { KpiStrip, insightsCopy, type KpiItem } from '../components/insights'
import { inboxCount } from './workspace-badges'
import { FleetSummary } from './FleetSummary'

// SCREENS-COMMAND: 13.05 screens 5-14, 68 and 126, the record screens of SCREENS-VOYAGE and SCREENS-CYBER, and the read-only screens of SCREENS-READONLY-A, SCREENS-READONLY-B and SCREENS-COMPLIANCE-2, over one server read. The server chooses the sections of each role;
// this file only lays them out. Colour marks a due date in the past or a declared critical severity, never "safe".
const commandCopy = localizedCopy('CommandDashboard_tsx_copy'), followUp = localizedCopy('FollowUp_tsx_copy')
type CommandCopy = (typeof commandCopy)['en']
const technical = localizedCopy('TechnicalRecords_tsx_copy'), safety = localizedCopy('SafetyEvents_tsx_copy'), analytics = localizedCopy('Analytics_tsx_copy'), departure = localizedCopy('DepartureReadiness_tsx_copy'),
  field = localizedCopy('FieldOps_tsx_copy'), risk = localizedCopy('RiskWorkspace_tsx_copy'), towage = localizedCopy('Towage_tsx_copy'), regulatory = localizedCopy('RegulatoryReview_tsx_copy'),
  pms = localizedCopy('PmsWorkspace_tsx_copy'), workOrder = localizedCopy('WorkOrderExecution_tsx_copy'), users = localizedCopy('UserAdmin_tsx_copy'),
  documents = localizedCopy('S9Wpc_tsx_copy'), trust = localizedCopy('DataTrust_tsx_copy'), reconciliation = localizedCopy('DataReconciliation_tsx_copy'), assurance = localizedCopy('IndustryAssurance_tsx_copy'),
  manning = localizedCopy('CrewCompliance_tsx_copy'), uat = localizedCopy('UatPilotGate_tsx_copy'), pilot = localizedCopy('PilotProgram_tsx_copy'), conflicts = localizedCopy('ConflictCenter_tsx_copy'), integration = localizedCopy('Integration_tsx_copy'), workflow = localizedCopy('Workflow_tsx_copy')
const pick = (copy: object, name: string): string | undefined => { const value = (copy as Record<string, unknown>)[name]; return typeof value === 'string' ? value : undefined }

// A state is named with the words of its owning module, then by the shared code dictionary (PO6-C); a code neither knows is marked, never raw.
export function rowStateText(language: Locale, row: CommandRow): string {
  const s = row.state
  const own = row.kind === 'DepartureDecision' ? pick(departure[language], 'decision_' + s)
    : row.kind === 'TugReadinessDecision' ? pick(field[language], 'decision_' + s)
    : row.kind === 'RiskAssessment' ? pick(risk[language], 'st_' + s)
    : row.kind === 'TowagePlan' ? pick(towage[language], 'state_' + s)
    : row.kind === 'RegulatoryReview' ? pick(regulatory[language], 'state_' + s)
    : row.kind === 'SafetyEvent' ? pick(safety[language], 's_' + s)
    : row.kind === 'SafetyInvestigation' ? pick(safety[language], 'is_' + s)
    : row.kind === 'ServiceReport' ? pick(technical[language], 'ss_' + s)
    : row.kind === 'MaintenancePostponement' ? pick(pms[language], 'st_' + s)
    : row.kind === 'WorkOrder' ? pick(workOrder[language], 'state' + s)
    : row.kind === 'IntegrationDefinition' ? pick(integration[language], 'st_' + s) ?? pick(risk[language], 'st_' + s)
    : row.kind === 'IntegrationRun' ? pick(integration[language], 'rs_' + s)
    : row.kind === 'WorkflowTask' ? pick(workflow[language], 'ph_' + s)
    : row.kind === 'InvitationDelivery' ? pick(users[language], 'delivery_' + s)
    : row.kind === 'ControlledDocument' ? pick(documents[language], 'ps_' + s) ?? pick(documents[language], 'is_' + s)
    : row.kind === 'RequiredControl' ? cyberWord(language, 'why_' + s)
    : row.kind === 'RequiredCertificate' && s.startsWith('CERTIFICATE_') ? pick(analytics[language], 'val_' + s.slice(12))
    : row.kind === 'RequiredEvidence' && s.startsWith('EVIDENCE_') ? pick(trust[language], 'fresh_' + s.slice(9))
    : row.kind === 'ControlEvidence' || row.kind === 'RequiredEvidence' ? pick(trust[language], 'ver_' + s)
    : row.kind === 'ReconciliationReport' ? pick(reconciliation[language], 'state_' + s)
    : row.kind === 'AssuranceImport' ? pick(assurance[language], 'import_' + s)
    : row.kind === 'AssuranceInspection' ? pick(safety[language], 's_' + s)
    : row.kind === 'RiskDecision' || row.kind === 'TowageDecision' ? pick(safety[language], 'rd_' + s)
    : row.kind === 'ManningDecision' ? pick(manning[language], 'dec_' + s)
    : row.kind === 'UatRun' ? pick(uat[language], 'run_' + s)
    : row.kind === 'SupportCheck' ? pick(uat[language], 'support_' + s)
    : row.kind === 'PilotGateDecision' ? pick(uat[language], 'decision_' + s)
    : row.kind === 'PilotIssue' ? pick(pilot[language], 'issue_' + s)
    : row.kind === 'PilotWeekClose' ? pick(pilot[language], 'outcome_' + s)
    : row.kind === 'PilotDecision' ? pick(pilot[language], 'decision_' + s)
    : row.kind === 'PilotMeasurement' ? pick(pilot[language], 'measurement_' + s)
    : row.kind === 'CertificateRenewal' && Object.hasOwn(RENEWAL_STATES, s) ? localizedText(language, RENEWAL_STATES[s as keyof typeof RENEWAL_STATES])
    : row.kind === 'PreSurveyChecklist' ? pick(surveyCopy[language], 'readiness' + s)
    : row.kind === 'WatchHandover' || row.kind === 'Voyage' || row.kind === 'ArrivalAssessment' ? voyageWord(language, 'st_' + s)
    : row.kind.startsWith('Cyber') ? cyberWord(language, 'st_' + s)
    : row.kind === 'CargoCase' ? cargoWord(language, 'st_' + s)
    : row.kind === 'ShipRecord' ? shipWord(language, 'st_' + s)
    : row.kind === 'DutyLedger' || row.kind === 'LearningCard' ? pick(planningCopy(language), 'st_' + s)
    : row.kind === 'PortActivity' ? pick(safety[language], 's_' + s) : undefined
  return own ?? pick(commandCopy[language], 'row_' + s) ?? (s === 'UNKNOWN' ? analytics[language].unknown : s === 'WITHHELD' ? analytics[language].withheld : s === 'UNREADABLE' ? commandCopy[language].unreadable : undefined) ?? pick(analytics[language], 'val_' + s) ?? codeWord(s, language)
}
const severityText = (language: Locale, row: CommandRow) => (row.kind.startsWith('Safety') ? pick(safety[language], 'sev_' + row.severity) : row.kind === 'UatFinding' ? pick(uat[language], 'severity_' + row.severity) : pick(technical[language], 'sv_' + row.severity)) ?? codeWord(row.severity ?? '', language)
// The type workspaces that list a vessel are named by their own titles.
const typeScreens: Record<string, CommandScreenId> = { TYPE_TANKER: 'tanker-workspace', TYPE_OIL_TANKER: 'oil-tanker-workspace', TYPE_CHEMICAL_TANKER: 'chemical-tanker-workspace',
  TYPE_GAS_TANKER: 'gas-tanker-workspace', TYPE_BULK: 'bulk-workspace', TYPE_CONTAINER: 'container-workspace' }
export const reasonText = (language: Locale, code: string) => (code.startsWith('WORKFLOW_') ? subjectName(code.slice(9), workflowCopyOf(language)) : undefined) ?? (code.startsWith('INTEGRATION_') ? runErrorText(code.slice(12), integration[language]) : undefined) ?? pick(commandCopy[language], 'why_' + code) ?? cyberWord(language, 'why_' + code) ?? cargoWord(language, 'why_' + code) ??
  (code.startsWith('PHASE_') ? pick(voyageCopy[language], code) : code.startsWith('MODE_') ? pick(departure[language], 'mode_' + code.slice(5)) : code === 'ASSESSMENT_OUTDATED' ? voyageCopy[language].outdated : undefined) ??
  (Object.hasOwn(typeScreens, code) ? localizedText(language, commandTitles[typeScreens[code]]) : code === 'FIELDS_UNREADABLE' ? commandCopy[language].unreadable : undefined) ??
  (code.startsWith('EVIDENCE_') ? pick(trust[language], 'fresh_' + code.slice(9)) : code.startsWith('SOURCE_FRESHNESS_') ? pick(technical[language], 'fr_' + code.slice(17)) : code === 'OVERDUE' ? analytics[language].val_OVERDUE : pick(technical[language], 'al_' + code)) ?? codeWord(code, language)
// Certificate fields keep the labels of the certificate form; a recorded assertion keeps the words of the certificate report.
const certificateFacts: Record<string, string> = { regulatory_basis: 'pairs.m_9bfd71e78b494846', declared_flag: 'pairs.m_59684b2de6555add', survey_window_start: 'pairs.m_628e6b3597efbb09', survey_window_end: 'pairs.m_1b853a028343f20e', availability: 'pairs.m_f5f657ff5920e9f4' }
const availabilityText: Record<string, string> = { Available: 'pairs.m_234d28f884ac32b6', Missing: 'pairs.m_64db0f6687a1b350', Review: 'pairs.m_5c7e52f1cd883154' }
function certificateFact(language: Locale, { key, value }: { key: string; value: string }) {
  const label = key === 'certificate_number' ? localizedTuple(declarationLabels.certificateNumber, language, 0) : key === 'issuer' ? localizedTuple(declarationLabels.issuer, language, 0)
    : key === 'issue_date' ? localizedTuple(declarationLabels.issueDate, language, 0) : certificateFacts[key] ? localizedText(language, certificateFacts[key]) : pick(commandCopy[language], 'fact_' + key) ?? key
  return { label, value: key === 'verification' ? pick(analytics[language], 'val_' + value) ?? value : key === 'availability' && availabilityText[value] ? localizedText(language, availabilityText[value]) : value }
}
// Recorded values keep the field names and the code labels of the owning module; the value itself is never converted.
export function factText(language: Locale, kind: string, fact: { key: string; value: string }): { label: string; value: string } {
  if (['Certificate', 'AuditPack', 'PreSurveyChecklist'].includes(kind)) return certificateFact(language, fact)
  if (['ImportBatch', 'IntegrationRun', 'AssuranceImport', 'InvitationDelivery', 'OfflineReceipt'].includes(kind)) return { label: pick(commandCopy[language], 'fact_' + fact.key) ?? fact.key, value: presentText(fact.value, language) }
  if (kind === 'CrewAssignment' || kind === 'DutyLedger') return { label: pick(commandCopy[language], 'fact_' + fact.key) ?? fact.key, value: presentText(fact.value, language) }
  if (kind === 'Voyage' || kind === 'WatchHandover') return { label: voyageFact(language, fact.key), value: presentText(fact.value, language) }
  // A ship record row names its kind, its code and its time; the code keeps the word of the record screen.
  if (kind === 'ShipRecord') return { label: shipWord(language, 'fact_' + fact.key) ?? fact.key, value: fact.key === 'occurred_at' ? fact.value : shipWord(language, 'o_' + fact.value) ?? shipWord(language, 'k_' + fact.value) ?? shipWord(language, 'r_' + fact.value) ?? fact.value }
  const daily = kind.endsWith('DailyLog') ? kind.slice(0, -8) as DailyKind : null, ship = kind === 'PortActivity' ? 'Port' : kind === 'FuelRecord' ? 'Fuel' : null
  const fields: readonly { key: string; en: string; tr: string }[] = daily ? dailyFields(daily) : ship ? shipOpsFields(ship) : kind === 'Downtime' ? downtimeFieldInfo() : []
  const option = daily ? (dailyFields(daily).some(f => f.key === fact.key && f.kind === 'enum') ? dailyOptionLabel(fact.value, language) : fact.value) : ship && ['activity_type', 'record_type', 'fuel_type'].includes(fact.key) ? shipOpsOptionLabel(fact.value, language === 'en')
    : kind === 'Downtime' && fact.key === 'downtime_type' ? downtimeCodeLabel(fact.value, language === 'en') : fact.value
  return { label: localizedLabel(fields.find(f => f.key === fact.key), language) ?? fact.key, value: presentText(option, language) }
}
const contextText = (language: Locale, key: string) => { const info = profileFields.find(f => f[0] === key); return key === 'company' ? commandCopy[language].company : info ? localizedLabel({ tr: info[2], en: info[3] }, language) : key }
// What a list does not say. The same sentence stands next to every list of that source.
const sectionNotes: Record<string, 'note_types' | 'note_position' | 'note_handover' | 'note_evidence' | 'note_offline' | 'note_certificates' | 'note_certificate_words' | 'note_packs' | 'note_draught' | 'note_crew_terms' | 'note_rest_records'> = { crew_terms: 'note_crew_terms', rest_records: 'note_rest_records', vessel_types: 'note_types', vessel_types_other: 'note_types', noon_reports: 'note_position', deck_navigation: 'note_position',
  deck_handover_notes: 'note_handover', engine_handover_notes: 'note_handover', evidence_verified: 'note_evidence', offline_permissions: 'note_offline',
  certificate_register: 'note_certificates', survey_certificates: 'note_certificates', ism_certificates: 'note_certificate_words', mlc_certificates: 'note_certificate_words', security_certificates: 'note_certificate_words',
  ballast_certificates: 'note_certificate_words', loadline_certificates: 'note_certificate_words', marpol_certificates: 'note_certificate_words', audit_packs: 'note_packs', draught_records: 'note_draught' }
const titleText = (language: Locale, row: CommandRow) => row.kind === 'SafetyEvent' && row.title ? pick(safety[language], 'cat_' + row.title) ?? row.title
  // The title of an import batch or a run is the kind of data in it.
  : (row.kind === 'ImportBatch' || row.kind === 'IntegrationRun') && row.title ? pick(integration[language], 'ts_' + row.title) ?? row.title
  // The title of an offline row is the source code of the conflict screen.
  : row.kind.startsWith('Offline') && row.title ? pick(conflicts[language].sources, row.title) ?? (row.title === 'safetyEvent' ? linkText(language, 'safety-events') : row.title)
  : row.kind === 'WatchHandover' ? voyageWord(language, 'dep_' + row.title) ?? row.title
  : row.kind === 'ShipRecord' && row.title ? shipWord(language, 'k_' + row.title) ?? row.title
  // PO6-D: the title of a crew assignment is its position code (ABLE_SEAFARER_DECK); it is shown by the position's readable name.
  : row.kind === 'CrewAssignment' && row.title ? positionLabel(row.title, language) ?? row.title : row.title
const sectionText = (language: Locale, key: string) => pick(commandCopy[language], 'sec_' + key) ?? pick(technical[language], 'sec_' + key) ?? key
const utilityLabels: Record<string, string> = { 'system-health': 'pairs.m_4e40e458d82d0a06', 'notification-escalation': 'pairs.m_11fcfe7e5ea66ca5', 'offline-conflict-center': 'pairs.m_494839deca172186' }
const linkText = (language: Locale, key: string) => Object.hasOwn(lensLabels, key) ? localizedTuple(lensLabels[key], language, 1) : utilityLabels[key] ? localizedText(language, utilityLabels[key]) : key

export const commandTitles: Record<CommandScreenId, string> = {
  'command-center': 'pairs.m_5c0a1d3e7b9f2401', 'production-home': 'pairs.m_5c0a1d3e7b9f2402', 'command-bridge': 'pairs.m_5c0a1d3e7b9f2403', 'fleet-dashboard': 'pairs.m_5c0a1d3e7b9f2404',
  'vessel-dashboard': 'pairs.m_5c0a1d3e7b9f2405', 'master-dashboard': 'pairs.m_5c0a1d3e7b9f2406', 'dpa-dashboard': 'pairs.m_5c0a1d3e7b9f2407', 'chief-engineer-dashboard': 'pairs.m_5c0a1d3e7b9f2408',
  'chief-officer-dashboard': 'pairs.m_5c0a1d3e7b9f2409', 'crew-dashboard': 'pairs.m_5c0a1d3e7b9f240a', 'auditor-dashboard': 'pairs.m_5c0a1d3e7b9f240b', 'admin-dashboard': 'pairs.m_5c0a1d3e7b9f240c',
  'my-vessel': 'pairs.m_a2e0002000000005', 'tug-workspace': 'pairs.m_5c0a1d3e7b9f2502', 'operations-workspace': 'pairs.m_5c0a1d3e7b9f2503',
  'ship-operations': 'pairs.m_5c0a1d3e7b9f2504', 'vessel-type-hub': 'pairs.m_5c0a1d3e7b9f2505', 'tanker-workspace': 'pairs.m_5c0a1d3e7b9f2506',
  'oil-tanker-workspace': 'pairs.m_5c0a1d3e7b9f2507', 'chemical-tanker-workspace': 'pairs.m_5c0a1d3e7b9f2508', 'gas-tanker-workspace': 'pairs.m_5c0a1d3e7b9f2509',
  'bulk-workspace': 'pairs.m_5c0a1d3e7b9f250a', 'container-workspace': 'pairs.m_5c0a1d3e7b9f250b', 'special-ship-profile': 'pairs.m_5c0a1d3e7b9f250c',
  'voyage-live': 'pairs.m_5c0a1d3e7b9f250d', 'arrival-readiness': 'pairs.m_5c0a1d3e7b9f250e', 'environmental-ops': 'pairs.m_5c0a1d3e7b9f250f',
  'colreg-navigation': 'pairs.m_5c0a1d3e7b9f2510', 'watch-handover': 'pairs.m_5c0a1d3e7b9f2511',
  'controlled-knowledge': 'pairs.m_5c0a1d3e7b9f2601', 'evidence-quality': 'pairs.m_5c0a1d3e7b9f2602', 'integration-hub': 'pairs.m_5c0a1d3e7b9f2603', 'integration-events': 'pairs.m_1305000000000163', 'decision-center': 'pairs.m_5c0a1d3e7b9f2604', 'mobile-operations': 'pairs.m_5c0a1d3e7b9f2605',
  // PO 23.12.2026: the page carries the name of its menu entry (Gelen kutum), not its former name.
  'mobile-task-center': 'pairs.m_a2e0002000000002', 'seafarer-welfare': 'pairs.m_13a0000000000002', 'pilot-mode': 'pairs.m_5c0a1d3e7b9f2607', 'production-readiness': 'pairs.m_5c0a1d3e7b9f2608', 'cyber-incident': 'pairs.m_5c0a1d3e7b9f2609',
  'cargo-applicability': 'pairs.m_5c0a1d3e7b9f2801', 'imdg-control': 'pairs.m_5c0a1d3e7b9f2802', 'bulk-cargo-readiness': 'pairs.m_5c0a1d3e7b9f2803', 'dangerous-goods-response': 'pairs.m_5c0a1d3e7b9f2804',
  'cyber-control': 'pairs.m_5c0a1d3e7b9f260a', 'cyber-readiness': 'pairs.m_5c0a1d3e7b9f260b', 'cyber-readiness-dashboard': 'pairs.m_5c0a1d3e7b9f260c',
  'safety-digital-twin': 'pairs.m_13b0000000000002', 'regulatory-ai-governance': 'pairs.m_13b0000000000004', 'safety-culture-pulse': 'pairs.m_13b0000000000006', 'customer-value': 'pairs.m_13b0000000000007', 'poseidon-copilot': 'pairs.m_13b0000000000008',
  'psc-readiness-2026': 'pairs.m_5c0a1d3e7b9f2701', 'statutory-readiness': 'pairs.m_5c0a1d3e7b9f2702', 'cert-document-register': 'pairs.m_5c0a1d3e7b9f2703', 'inspection-memory': 'pairs.m_5c0a1d3e7b9f2704', 'assurance-review': 'pairs.m_5c0a1d3e7b9f2705', 'auditor-mode': 'pairs.m_5c0a1d3e7b9f2706', 'ism-certification': 'pairs.m_5c0a1d3e7b9f2707', 'mlc-certification': 'pairs.m_5c0a1d3e7b9f2708', 'isps-security': 'pairs.m_5c0a1d3e7b9f2709', 'bwm-compliance': 'pairs.m_5c0a1d3e7b9f270a', 'loadline-control': 'pairs.m_5c0a1d3e7b9f270b', 'environmental-records': 'pairs.m_5c0a1d3e7b9f270c',
}

export function CommandDashboardWorkspace() {
  const [language] = useAppLanguage()
  // The screen of this page load is fixed; another screen is another page.
  const [screen] = useState(() => readCommandRoute(window.location.pathname).screen ?? 'command-center')
  const [href, navigate] = useAnalyticsLocation('/app/' + screen)
  const route = readCommandRoute(href), vessel = route.vessel
  const load = useCallback((signal: AbortSignal) => readCommandDashboard(screen, signal, vessel ?? undefined), [screen, vessel])
  return <AnalyticsShell titleKey={commandTitles[screen]} description={() => pick(commandCopy[language], 'desc_' + screen.replaceAll('-', '_')) ?? commandCopy[language].desc_type_workspace} invalid={route.invalid || route.screen !== screen}
    load={load} vessel={vessel} onNavigate={navigate}>
    {(data, t) => <CommandScreen key={data.asOf} record={route.record} data={data} t={t} c={commandCopy[language]} language={language} onNavigate={navigate}/>}
  </AnalyticsShell>
}

// Same screens as CommandScreen.Queue on the server.
const queueScreens: readonly CommandScreenId[] = ['command-center', 'production-home', 'tug-workspace', 'operations-workspace', 'decision-center', 'mobile-task-center']
// The pages about one list: that list comes first, summaries and related lists after it.
const linedScreens: readonly CommandScreenId[] = ['cyber-control', 'cyber-incident', 'cyber-readiness-dashboard', 'safety-culture-pulse', 'controlled-knowledge']
type ViewProps = { data: CommandDashboard; t: AnalyticsCopy; c: CommandCopy; language: Locale; onNavigate: (href: string) => void }
function CommandScreen({ data, t, c, language, onNavigate, record }: ViewProps & { record?: RecordRoute }) {
  const path = '/app/' + data.screenId, scope = commandScopes[data.screenId], queued = queueScreens.includes(data.screenId)
  // The record screens write their own record in the panel; the caller's read right decides whether that section exists.
  const own = data.sections.some(s => s.key === ownSection(data.screenId)) ? data.screenId as RecordScreen : null
  const cyber = cyberSections(data.screenId, data.vesselId).filter(key => data.sections.some(s => s.key === key))
  const cargo = data.sections.some(s => s.key === cargoSection(data.screenId)) ? cargoSection(data.screenId) : undefined
  const shipOwn = shipSections(data.screenId, data.vesselId, data.sections.map(s => s.key))
  // QA-009 (UAT 30.12.2026): without a vessel (none in the address and none in the top bar) the page shows the fleet summary of the
  // vessels the server returned for this reader, not a "choose a vessel" list. Without a vessel the server reads no figure of this
  // page, so every vessel's state stays unknown; a row opens the page for that vessel.
  const vesselChoice = <FleetSummary id={data.screenId} language={language} vessels={data.vessels} open={id => onNavigate(`${path}?vessel=${id}`)}/>
  // UX-OPS-GRID: an operation page opens on its records; without the right to read them on every vessel it asks for one vessel.
  const recordPage = isRecordScreen(data.screenId), readable = !!own || !!cargo || shipOwn.length > 0
  const grid = recordPage && <ScreenGrid screen={data.screenId} path={path} vessel={data.vesselId} kind={record?.kind ?? null} language={language} go={onNavigate} fallback={data.vesselId ? undefined : vesselChoice}
    onVessel={id => onNavigate(`${path}?vessel=${id}${record?.kind ? `&kind=${record.kind}` : ''}`)}/>
  // UX-PEOPLE-GRID: on these pages the list comes first. Above it stands one line with the calculation time and the short form of the limits.
  const lined = linedScreens.includes(data.screenId)
  const Fleet = data.vesselId ? null : data.screenId === 'cyber-control' ? CyberControlFleet : data.screenId === 'cyber-incident' ? CyberCaseFleet : null, declared = cyber.length > 0 || Fleet !== null
  // UAT-QA-031: the short limit of the page is in the About details of the line, with the full wording.
  const page: PageContext = { line: <span>{t.asOf}: <DateTimeText value={data.asOf}/></span>, full: <><p>{shortNotice(declared ? 'declared' : 'readOnly', language)}</p><p>{declared ? voyageCopy[language].notice : c.notice} {t.basis}.</p></>,
    filter: scope !== 'TENANT' && <VesselFilter id="command-vessel" language={language} vessels={data.vessels} value={data.vesselId} onChange={id => onNavigate(id ? `${path}?vessel=${id}` : path)}/> }
  const fleet = Fleet && <><ContextLine language={language} details={page.full}>{page.line}</ContextLine><Fleet language={language} go={onNavigate} fallback={vesselChoice}/></>
  if (scope === 'VESSEL_REQUIRED' && !data.vesselId) return fleet || grid || vesselChoice
  // UXF-01: the assistant page is the conversation itself, full width; the side panel of every page shows the same one.
  if (data.screenId === 'poseidon-copilot') return <CopilotChatPage language={language} vessel={data.vesselId} onNavigate={onNavigate}/>
  if (recordPage && readable && data.vesselId && record?.record) {
    const vessel = data.vesselId, kinds = shipOwn.length > 0 ? screenKinds(data.screenId) : [], kind = kinds.find(k => k === record.kind) ?? kinds[0]
    const nav: RecordNav = { record: record.record, mode: record.mode, go: onNavigate, href: (id, mode) => recordHref(path, window.location.search, vessel, id, mode), back: recordListHref(path, window.location.search) }
    return <>
      <p className="technical-note"><strong>{data.vessels[0]?.code} · {data.vessels[0]?.name}</strong></p>
      <AboutNote language={language}>{voyageCopy[language].notice}</AboutNote>
      {own ? <VoyageRecordsPanel screen={own} vessel={vessel} language={language} nav={nav}/> : cargo ? <CargoRecordsPanel screen={data.screenId} vessel={vessel} language={language} onNavigate={onNavigate} nav={nav}/>
        : <ShipRecordPanel key={kind} kind={kind} vessel={vessel} language={language} nav={nav}/>}
    </>
  }
  const contextFacts = data.context.length > 0 && <dl className="command-facts">{data.context.map(f => <div key={f.key} data-state={f.state}><dt>{contextText(language, f.key)}</dt>
      <dd>{f.value !== null && f.value !== undefined ? presentText(f.value, language) : (f.state === 'WITHHELD' ? t.withheld : f.state === 'UNREADABLE' ? c.unreadable : t.val_NOT_RECORDED)}</dd></div>)}</dl>
  const card = !!data.vesselId && vesselCardScreens.includes(data.screenId) && !own && !cyber.length && !cargo && !shipOwn.length
  // QA-032 (UAT 29.12.2026): the own inbox is one work list (task, vessel, due date, owner). Its entries stand in that list, so no section
  // card repeats them, and a list whose module collects nothing or is not set up adds no empty card. Only a work list that could not be
  // read keeps its card, so "unknown" is never hidden as "none".
  const inbox = data.screenId === 'mobile-task-center', inboxTotal = inbox ? inboxCount(data) : null
  const inboxEmpty = (s: CommandDashboard['sections'][number]) => inbox && !(s.kind !== 'RECORD' && (s.state === 'UNAVAILABLE' || s.state === 'VESSEL_REQUIRED'))
  const groups = (only: string) => sectionGroups.filter(group => !only || group === only).map(group => { const sections = data.sections.filter(s => !inboxEmpty(s) && s.group === group && s.key !== ownSection(data.screenId) && !cyber.includes(s.key) && !(fleet && s.key === 'cyber_case') && s.key !== cargo && !shipOwn.includes(s.key)); return sections.length > 0 &&
      <section key={group} aria-labelledby={'command-' + group} data-group={group}><h2 id={'command-' + group}>{pick(c, 'group_' + group)}</h2>
        {sections.map(s => <SectionPanel key={s.key} section={s} folded={queued} data={data} t={t} c={c} language={language} onNavigate={onNavigate}/>)}</section> })
  if (card) return <VesselCard data={data} t={t} c={c} language={language} onNavigate={onNavigate} context={contextFacts} groups={groups} path={path}/>
  const links = data.links.length > 0 && <nav className="technical-panel" aria-label={c.related}><h2>{c.related}</h2><ul className="command-links">{data.links.map(l =>
      <li key={l.key}><Button variant="link" onClick={() => onNavigate(l.href)}>{linkText(language, l.key)}</Button></li>)}</ul></nav>
  if (lined) return <>
    {fleet || (cyber.length > 0 ? <CyberRecordsPanel key={data.screenId + data.vesselId} sections={cyber} vessel={data.vesselId} language={language} onNavigate={onNavigate} page={page}/>
      : data.screenId === 'safety-culture-pulse' ? <SafetyCulturePanel language={language} onNavigate={onNavigate} page={page}/>
      : <><ContextLine language={language} details={page.full}>{page.line}{(data.vesselId || data.screenId !== 'controlled-knowledge') && page.filter}</ContextLine>
        {data.screenId === 'controlled-knowledge' && <DocumentFleet key={data.vesselId} language={language} go={onNavigate} vessel={data.vesselId} onVessel={id => onNavigate(`${path}?vessel=${id}`)}/>}</>)}
    {contextFacts}{data.indicators.length > 0 && <Indicators data={data} t={t} c={c} onNavigate={onNavigate}/>}{groups('')}{links}
  </>
  return <>
    {data.vesselId ? <div className="technical-actions"><strong>{data.vessels[0]?.code} · {data.vessels[0]?.name}</strong>
        <Button variant="outline" size="sm" onClick={() => onNavigate(path)}>{scope === 'VESSEL_REQUIRED' ? c.changeVessel : t.allVessels}</Button></div>
      : scope === 'VESSEL_OPTIONAL' && <EnterpriseField label={t.vessel} htmlFor="command-vessel"><select id="command-vessel" value="" onChange={e => onNavigate(`${path}?vessel=${e.target.value}`)}>
          <option value="">{t.allVessels}</option>{data.vessels.map(v => <option key={v.id} value={v.id}>{v.code} · {v.name}</option>)}</select></EnterpriseField>}
    <p className="technical-note">{t.asOf}: <DateTimeText value={data.asOf}/> · {t.basis}</p>
    <AboutNote language={language}>{own || cargo || shipOwn.length > 0 || data.screenId === 'operations-workspace' ? voyageCopy[language].notice : c.notice}</AboutNote>
    {contextFacts}
    {dashboardScreens.includes(data.screenId) && <KpiStrip data-testid="dashboard-kpis" label={insightsCopy[language].keyFigures} items={dashboardFigures(data, t, c, language)}/>}
    {data.screenId === 'command-center' && data.canSearch && <CommandSearch language={language} onNavigate={onNavigate}/>}
    {data.screenId === 'admin-dashboard' && <SettingsHub language={language} onNavigate={onNavigate}/>}
    {data.screenId === 'regulatory-ai-governance' && <><MachineBoundaries f={followUp[language]} language={language}/>
      <CopilotPanel key={data.screenId + data.vesselId} ask={false} vessel={data.vesselId} language={language} onNavigate={onNavigate}/></>}
    {data.screenId === 'customer-value' && <CustomerValuePanel language={language} onNavigate={onNavigate}/>}
    {/* Sefer merkezi: the voyages of every ship, or of the chosen one, come first; the work list and the sections follow. */}
    {data.screenId === 'operations-workspace' && <VoyageGrid key={data.vesselId} path="/app/voyage-live" vessel={data.vesselId} language={language} go={onNavigate} fallback={null}/>}
    {/* QA-032: "at least 0" says nothing; a partial count of zero reads as unknown. */}
    {queued && !inbox && <p className="command-open" data-testid="command-open-tasks">{c.openTasks}: <strong>{data.openTasks.value === null || (data.openTasks.partial && data.openTasks.value === 0) ? t.unknown
      : data.openTasks.partial ? fill(t.atLeast, { value: data.openTasks.value }) : data.openTasks.value}</strong></p>}
    {data.indicators.length > 0 && <Indicators data={data} t={t} c={c} onNavigate={onNavigate}/>}
    {queued && <section className="technical-panel" aria-labelledby="command-queue" data-testid="command-queue"><h2 id="command-queue">{c.queueTitle}</h2><p className="technical-note">{c.queueNote}</p>
      {/* QA-032: the inbox is always the one list with the standard empty state; its count is the menu badge (workspace-badges.ts inboxCount). */}
      {inboxTotal?.state === 'UNKNOWN' && <p className="technical-note" data-testid="inbox-incomplete">{c.inboxIncomplete}</p>}
      {inboxTotal?.state === 'KNOWN' && inboxTotal.count > data.queue.length && <p className="technical-note">{fill(c.moreRows, { total: inboxTotal.count, shown: data.queue.length })}</p>}
      {data.screenId === 'production-home' && data.queue.length ? <QueueBoard data={data} t={t} c={c} language={language} onNavigate={onNavigate}/>
        : data.queue.length || inbox ? <QueueGrid rows={data.queue} data={data} t={t} c={c} language={language} onNavigate={onNavigate}/> : <p role="status">{c.emptyList}</p>}</section>}
    {readable && data.vesselId && grid}
    {recordPage && shipOwn.length > 0 && data.vesselId && screenKinds(data.screenId).filter(k => isBook(k) && k === (record?.kind ?? screenKinds(data.screenId)[0])).map(k => <ShipBookPanel key={k} kind={k} vessel={data.vesselId!} language={language}/>)}
    {cargo && !recordPage && data.vesselId && <CargoRecordsPanel key={data.screenId + data.vesselId} screen={data.screenId} vessel={data.vesselId} language={language} onNavigate={onNavigate}/>}
    {shipOwn.length > 0 && !recordPage && data.vesselId && <ShipRecordsPanel key={data.screenId + data.vesselId} screen={data.screenId} sections={shipOwn} vessel={data.vesselId} language={language}/>}
    {groups('')}
    {links}
  </>
}

// DESIGN-D5-20261206 (Panolar.dc.html "şerit KPI satırı"): the role dashboards open with one strip of figures. Every figure is a
// server total: the open-task count and the task / exception lists in server order. A list the server could not read is
// "unknown", a list whose module collects nothing is "no data"; neither is shown as 0. Only an exception list with entries
// gets the warning tone; no figure is ever green.
const dashboardScreens: readonly CommandScreenId[] = ['command-center', 'master-dashboard', 'chief-engineer-dashboard', 'dpa-dashboard', 'fleet-dashboard']
export function dashboardFigures(data: CommandDashboard, t: AnalyticsCopy, c: CommandCopy, language: Locale): KpiItem[] {
  const open: KpiItem[] = queueScreens.includes(data.screenId) ? [{ id: 'open-tasks', label: c.openTasks, state: data.openTasks.value === null ? 'unknown' : 'value',
    value: data.openTasks.value === null ? undefined : data.openTasks.partial ? fill(t.atLeast, { value: data.openTasks.value }) : data.openTasks.value }] : []
  const lists = data.sections.filter(s => s.kind !== 'RECORD' && s.state !== 'VESSEL_REQUIRED').slice(0, 6 - open.length).map((s): KpiItem => {
    const note = pick(c, 'group_' + s.group)
    if (s.state === 'NOT_COLLECTED') return { id: s.key, label: sectionText(language, s.key), state: 'no-data', note }
    if (s.state !== 'AVAILABLE' || s.total === null) return { id: s.key, label: sectionText(language, s.key), state: 'unknown', note }
    return { id: s.key, label: sectionText(language, s.key), state: 'value', value: s.partial ? fill(t.atLeast, { value: s.total }) : s.total, note,
      tone: s.kind === 'EXCEPTION' && s.total > 0 ? 'warning' : 'neutral' }
  })
  return [...open, ...lists]
}

// DESIGN-WAVE3-20261206 (GemiKarti.dc.html): the vessel screens as one vessel card. Figures are section totals the server
// read; a source it could not read shows "Unknown", never 0. Recorded profile values are declared, not verified.
const vesselCardScreens: readonly CommandScreenId[] = ['vessel-dashboard', 'my-vessel']
const rowTone = (row: CommandRow): BadgeTone => row.severity === 'CRITICAL' || row.reasons.includes('OVERDUE') ? 'danger' : row.severity ? 'warning' : 'neutral'
function VesselCard({ data, t, c, language, onNavigate, context, groups, path }: ViewProps & { context: ReactNode; groups: (only: string) => ReactNode; path: string }) {
  const k = cardsCopy[language], vessel = data.vessels[0], [tab, setTab] = useState('')
  const present = sectionGroups.filter(g => data.sections.some(s => s.group === g))
  const facts: EntityFact[] = data.sections.filter(s => s.kind !== 'RECORD').slice(0, 4).map(s => ({ id: s.key, label: sectionText(language, s.key),
    value: s.state === 'AVAILABLE' && s.total !== null ? (s.partial ? fill(t.atLeast, { value: s.total }) : s.total) : null,
    tone: s.state === 'AVAILABLE' && s.total ? (s.kind === 'EXCEPTION' ? 'warning' : undefined) : undefined }))
  return <>
    <p className="technical-note">{t.asOf}: <DateTimeText value={data.asOf}/> · {t.basis}</p>
    <AboutNote language={language}>{c.notice}</AboutNote>
    <EntityCard data-testid="vessel-card" monogram={monogram(vessel?.name, 3)} title={vessel?.name ?? ''} meta={[vessel?.code, vessel?.kind === 'Tug' ? t.val_TUG : t.val_SHIP].filter(Boolean).join(' · ')}
      actions={<Button variant="outline" size="sm" onClick={() => onNavigate(path)}>{c.changeVessel}</Button>}
      facts={facts} factsLabel={k.keyFigures} tabs={[{ id: '', label: k.all }, ...present.map(g => ({ id: g, label: pick(c, 'group_' + g) ?? g, count: data.sections.filter(s => s.group === g).length }))]}
      activeTab={tab} onTabChange={setTab} tabsLabel={k.tabs}
      aside={<><h3>{k.vesselInfo}</h3><Badge tone="unknown">{k.declaredUnverified}</Badge>{context || <p className="technical-note">{t.val_NOT_RECORDED}</p>}</>} asideLabel={k.vesselInfo}>
      {data.indicators.length > 0 && !tab && <Indicators data={data} t={t} c={c} onNavigate={onNavigate}/>}
      {groups(tab)}
      {data.links.length > 0 && !tab && <nav className="technical-panel" aria-label={c.related}><h2>{c.related}</h2><ul className="command-links">{data.links.map(l =>
        <li key={l.key}><Button variant="link" onClick={() => onNavigate(l.href)}>{linkText(language, l.key)}</Button></li>)}</ul></nav>}
    </EntityCard>
  </>
}

// DESIGN-WAVE3-20261206 (Bugun.dc.html): the production home queue as the next item and "Sırada" tabs by list. The server order
// (nearest due date first) is kept; the hero is that first row, not a choice of the browser.
function QueueBoard({ data, c, language, onNavigate }: ViewProps) {
  const k = cardsCopy[language], [first, ...rest] = data.queue, vessels = new Map(data.vessels.map(v => [v.id, v]))
  const label = (r: CommandRow) => [r.reference, titleText(language, r)].filter(Boolean).join(' · ') || c.openRecord
  const meta = (r: CommandRow) => [sectionText(language, r.section), r.vesselId && !data.vesselId ? vessels.get(r.vesselId)?.code : null].filter(Boolean).join(' · ')
  const item = (r: CommandRow): QueueItem => ({ id: [r.section, r.sourceId, r.reference].join(), kind: kindTile(sectionText(language, r.section)), kindLabel: sectionText(language, r.section),
    title: label(r), meta: <>{meta(r)}{r.dueDate && <> · {c.colDue}: <DateTimeText value={r.dueDate}/></>}</>, status: { label: rowStateText(language, r), tone: rowTone(r) },
    onOpen: r.href ? () => onNavigate(r.href!) : undefined })
  const lists = [...new Set(rest.map(r => r.section))]
  return <div className="today-board today-board-single" data-testid="queue-board">
    <HeroTaskCard aria-label={k.heroNext} eyebrow={k.heroNext} status={{ label: rowStateText(language, first), tone: rowTone(first) }} reference={sectionText(language, first.section)}
      title={label(first)} dueLabel={c.colDue} due={first.dueDate ? <DateTimeText value={first.dueDate}/> : undefined}
      note={first.reasons.length ? first.reasons.map(x => reasonText(language, x)).join(' · ') : undefined}
      actions={first.href ? <a href={first.href} onClick={e => { e.preventDefault(); onNavigate(first.href!) }}>{k.openRecord}</a> : undefined}/>
    <TaskQueue title={k.queueTitle} emptyNote={c.emptyList} tabs={[{ id: '', label: k.all, items: rest.map(item) },
      ...lists.map(section => ({ id: section, label: sectionText(language, section), items: rest.filter(r => r.section === section).map(item) }))]}/>
  </div>
}

// 17.01 §32-33 and 60.03: the limits of machine assistance.
// UAT-QA-031: these limits are a standing explanation of the page, not a warning; they sit in its closed About note.
function MachineBoundaries({ f, language }: { f: (typeof followUp)['en']; language: Locale }) {
  return <AboutNote language={language}><section aria-labelledby="machine-limits" data-testid="machine-limits"><h2 id="machine-limits">{f.limits}</h2>
    <ul>{[f.limitOwn, f.limitSource, f.limitAct, f.limitHuman].map(text => <li key={text}>{text}</li>)}</ul></section></AboutNote>
}

function SectionPanel({ section: s, folded, ...view }: ViewProps & { section: CommandSection; folded: boolean }) {
  const { t, c, language } = view, title = sectionText(language, s.key)
  const missing = s.expectedVessels - s.readVessels
  const table = s.rows.length > 0 && (isRegisterScreen(view.data.screenId) ? <SectionGrid section={s} {...view}/> : <RowTable rows={s.rows} {...view}/>)
  return <section className="technical-panel command-section" data-section={s.key} data-state={s.state} aria-label={title}>
    <h3>{title}{s.total !== null && <span> ({s.partial ? fill(t.atLeast, { value: s.total }) : s.total})</span>} <Badge tone="neutral">{pick(c, 'kind_' + s.kind)}</Badge></h3>
    {s.state !== 'AVAILABLE' ? <p role="status">{s.reason === 'LIST_NOT_APPROVED' ? c.listMissing : pick(c, 'state_' + s.state)}{s.state === 'UNAVAILABLE' && s.reason && <> · {pick(c, 'reason_' + s.reason) ?? <SystemValue value={s.reason}/>}</>}{s.reason === 'LIST_NOT_APPROVED' && <> <Button type="button" variant="outline" size="sm" onClick={() => view.onNavigate(rulesHref)}>{ruleCopyOf(language).openRules}</Button></>}</p> : <>
      {s.coverage && <><p data-testid="coverage"><strong>{fill(c.coverageLine, { covered: s.coverage.covered, required: s.coverage.required })}</strong></p><RuleLine rule={s.coverage.rule} kind={s.coverage.rule.kind} language={language} go={view.onNavigate}/></>}
      {missing > 0 && <p className="technical-note">{fill(t.covNotCollected, { count: missing, total: s.expectedVessels })}</p>}
      {s.partial && <p className="technical-note">{t.partial}</p>}
      {/* UAT-QA-031: what a list's values are not (declared, not current, not proof) is in the section's About note; the scope of a
          word-matched list stays visible because it says which records are in it. */}
      {Object.hasOwn(sectionNotes, s.key) && (sectionNotes[s.key] === 'note_certificate_words' ? <p className="technical-note">{c[sectionNotes[s.key]]}</p>
        : <AboutNote language={language}>{c[sectionNotes[s.key]]}</AboutNote>)}
      {!s.rows.length ? <p role="status">{s.kind === 'RECORD' ? c.emptyRecords : c.emptyList}</p> : folded ? <details><summary>{c.showRows}</summary>{table}</details> : table}
      {s.total !== null && s.total > s.rows.length && <p className="technical-note">{fill(c.moreRows, { total: s.total, shown: s.rows.length })}</p>}
    </>}
  </section>
}

// PO UAT 23.12.2026 ("Grid olmayan sayfalar"): the certificate, survey, PSC and statutory record pages show each list on the standard grid
// (search, sortable columns, column filters, paging, row command). The values are the same as in the plain table; a code the page has no
// word for is shown by the shared code dictionary (business words first, the code only as secondary detail), and no state is ever green.
const registerScreens: readonly CommandScreenId[] = ['psc-readiness-2026', 'statutory-readiness', 'cert-document-register', 'ism-certification', 'mlc-certification', 'isps-security',
  'bwm-compliance', 'loadline-control', 'environmental-records',
  // PO6-D (same report, "Personel ve denetim" and "Ayarlar"): the inspection history, the audit and finding review, the auditor view and the
  // data exchange records are record lists too.
  'inspection-memory', 'assurance-review', 'auditor-mode', 'integration-events', 'seafarer-welfare']
export const isRegisterScreen = (screen: CommandScreenId) => registerScreens.includes(screen)
/** The page's own word; when it only returned the code back, the shared dictionary names it. */
const known = (text: string, code: string, language: Locale) => text === code && looksLikeCode(code) ? codeLabel(code, language) : text
const Word = ({ text, code, language }: { text: string; code: string; language: Locale }) => text === code && looksLikeCode(code) ? <CodeLabel code={code} language={language}/> : <>{text}</>
type FactRow = { row: CommandRow; facts: Record<string, string> }
function SectionGrid({ section: s, data, t, c, language, onNavigate }: ViewProps & { section: CommandSection }) {
  const [query, setQuery] = useGridQueryState({ url: false })
  // PO6-D: one query per list. A page shows several lists, and the address of these pages takes no grid keys (readRecordRoute refuses them).
  const vessels = new Map(data.vessels.map(v => [v.id, v])), vesselColumn = !data.vesselId && s.rows.some(r => r.vesselId !== null), due = s.rows.some(r => r.dueDate !== null)
  const rows: FactRow[] = s.rows.map(row => ({ row, facts: Object.fromEntries(row.facts.map(f => { const x = factText(language, row.kind, f); return [f.key, known(x.value, f.value, language)] })) }))
  const factKeys = [...new Set(s.rows.flatMap(r => r.facts.map(f => f.key)))]
  const label = (r: CommandRow) => [r.reference, titleText(language, r)].filter(Boolean).join(' · ') || c.openRecord
  const vesselName = (r: CommandRow) => { const v = r.vesselId ? vessels.get(r.vesselId) : undefined; return v ? `${v.code} · ${v.name}` : '' }
  const state = (r: CommandRow) => known(rowStateText(language, r), r.state, language), reason = (code: string) => known(reasonText(language, code), code, language)
  const columns: GridColumn<FactRow>[] = [
    { key: 'record', keep: true, header: c.colRecord, value: ({ row }) => label(row), sortable: true, filter: { kind: 'text' },
      cell: ({ row }) => row.href ? <Button variant="link" onClick={() => onNavigate(row.href!)}>{label(row)}</Button> : label(row) },
    ...(vesselColumn ? [{ key: 'vessel', header: t.vessel, value: ({ row }: FactRow) => vesselName(row), sortable: true, filter: occurring(rows, ({ row }) => vesselName(row) || null, v => v) }] : []),
    ...factKeys.map((key): GridColumn<FactRow> => ({ key: 'fact_' + key, header: factText(language, s.rows.find(r => r.facts.some(f => f.key === key))!.kind, { key, value: '' }).label,
      value: r => r.facts[key] ?? '', cell: r => r.facts[key] ?? t.val_NOT_RECORDED, sortable: true })),
    { key: 'state', keep: true, header: t.status, value: ({ row }) => row.state, text: ({ row }) => [state(row), row.severity ? severityText(language, row) : ''].filter(Boolean).join(' '), sortable: true,
      filter: occurring(rows, ({ row }) => row.state, v => state(s.rows.find(r => r.state === v)!)),
      cell: ({ row }) => <div className="technical-status"><Badge tone="neutral" data-state={row.state}><Word text={rowStateText(language, row)} code={row.state} language={language}/></Badge>
        {row.severity && <Badge tone={row.severity === 'CRITICAL' ? 'danger' : 'warning'}>{severityText(language, row)}</Badge>}
        {row.reasons.includes('OVERDUE') && <Badge tone="danger">{reasonText(language, 'OVERDUE')}</Badge>}</div> },
    ...(due ? [{ key: 'due', header: c.colDue, value: ({ row }: FactRow) => row.dueDate ?? '', sortable: true, cell: ({ row }: FactRow) => row.dueDate ? <DateTimeText value={row.dueDate}/> : t.val_NOT_RECORDED }] : []),
    { key: 'notes', header: c.colNotes, value: ({ row }) => row.reasons.filter(x => x !== 'OVERDUE').map(reason).join(' · '), sortable: false,
      cell: ({ row }) => row.reasons.some(x => x !== 'OVERDUE') ? <ul className="technical-note">{row.reasons.filter(x => x !== 'OVERDUE').map(x => <li key={x}><Word text={reasonText(language, x)} code={x} language={language}/></li>)}</ul> : '' },
    { key: 'at', header: c.colAt, value: ({ row }) => row.at ?? '', sortable: true, cell: ({ row }) => row.at ? <DateTimeText value={row.at}/> : t.val_NOT_RECORDED },
  ]
  const open = ({ row }: FactRow) => { if (row.href) onNavigate(row.href) }
  return <EntityGrid id={'command-' + s.key} label={sectionText(language, s.key)} language={language} rows={rows} columns={columns} rowKey={({ row: r }) => [r.section, r.sourceId, r.reference].join()}
    rowLabel={({ row }) => label(row)} selection="single" query={query} onQueryChange={setQuery} onOpen={open} exportName={'command-' + s.key} emptyText={s.kind === 'RECORD' ? c.emptyRecords : c.emptyList}
    commands={[{ key: 'view', kind: 'view', hidden: ({ row }) => !row.href, run: ([r]) => open(r) }]}/>
}

function RowTable({ rows, data, t, c, language, onNavigate, withSection = false }: ViewProps & { rows: CommandRow[]; withSection?: boolean }) {
  const vessels = new Map(data.vessels.map(v => [v.id, v])), vesselColumn = !data.vesselId && rows.some(r => r.vesselId !== null)
  const due = rows.some(r => r.dueDate !== null)
  return <div className="analytics-table" tabIndex={0} role="region" aria-label={c.colRecord}><table>
    <thead><tr><th scope="col">{c.colRecord}</th>{withSection && <th scope="col">{c.colList}</th>}{vesselColumn && <th scope="col">{t.vessel}</th>}<th scope="col">{t.status}</th>
      {due && <th scope="col">{c.colDue}</th>}<th scope="col">{c.colAt}</th></tr></thead>
    <tbody>{rows.map(r => {
      const label = [r.reference, titleText(language, r)].filter(Boolean).join(' · ') || c.openRecord, vessel = r.vesselId ? vessels.get(r.vesselId) : undefined, target = r.href
      return <tr key={[r.section, r.sourceId, r.reference].join()} data-kind={r.kind}>
        <th scope="row">{target ? <Button variant="link" onClick={() => onNavigate(target)}>{label}</Button> : label}
          {!withSection && r.facts.length > 0 && <dl className="command-row-facts">{r.facts.map(f => { const x = factText(language, r.kind, f); return <div key={f.key}><dt>{x.label}</dt><dd>{x.value}</dd></div> })}</dl>}</th>
        {withSection && <td>{sectionText(language, r.section)}</td>}
        {vesselColumn && <td>{vessel ? `${vessel.code} · ${vessel.name}` : ''}</td>}
        <td><div className="technical-status"><Badge tone="neutral" data-state={r.state}>{rowStateText(language, r)}</Badge>
          {r.severity && <Badge tone={r.severity === 'CRITICAL' ? 'danger' : 'warning'}>{severityText(language, r)}</Badge>}
          {r.reasons.includes('OVERDUE') && <Badge tone="danger">{reasonText(language, 'OVERDUE')}</Badge>}</div>
          {r.reasons.some(x => x !== 'OVERDUE') && <ul className="technical-note">{r.reasons.filter(x => x !== 'OVERDUE').map(x => <li key={x}>{reasonText(language, x)}</li>)}</ul>}</td>
        {due && <td>{r.dueDate ? <DateTimeText value={r.dueDate}/> : t.val_NOT_RECORDED}</td>}
        <td>{r.at ? <DateTimeText value={r.at}/> : t.val_NOT_RECORDED}</td>
      </tr> })}</tbody>
  </table></div>
}

// The executive dashboard tiles over this screen's metrics. Without a vessel the fleet screen starts from the vessels.
function Indicators({ data, t, c, onNavigate }: Pick<ViewProps, 'data' | 't' | 'c' | 'onNavigate'>) {
  const [selected, setSelected] = useState(''), [kind, setKind] = useState('')
  const indicator: Indicator | undefined = data.indicators.find(i => i.metric.metricId === selected), fleet = data.screenId === 'fleet-dashboard' && !data.vesselId
  const vessels = kind ? data.vessels.filter(v => v.kind === kind) : data.vessels
  return <>
    {fleet && <><EnterpriseField label={c.vesselKind} htmlFor="command-kind"><select id="command-kind" value={kind} onChange={e => setKind(e.target.value)}>
        <option value="">{t.allVessels}</option><option value="Ship">{t.val_SHIP}</option><option value="Tug">{t.val_TUG}</option></select></EnterpriseField>
      <p className="technical-note" role="status">{fill(c.vesselCount, { count: vessels.length })}</p>
      {vessels.length > 0 ? <FleetGrid vessels={vessels} data={data} t={t} c={c} onNavigate={onNavigate}/> : <p role="status">{t.noVessels}</p>}</>}
    <section aria-label={t.indicators} className="analytics-tiles">{data.indicators.map(i => <Tile key={i.metric.metricId} indicator={i} vessel={data.vesselId} selected={!data.vesselId && i.metric.metricId === selected} t={t}
      onSelect={() => setSelected(i.metric.metricId === selected ? '' : i.metric.metricId)} onNavigate={onNavigate}/>)}</section>
    {!data.vesselId && indicator && <Breakdown indicator={indicator} vessels={vessels} t={t} onNavigate={onNavigate}/>}
  </>
}

// 61.03 §14: global search inside the command center. Same permission-filtered search as the header dialog.
function CommandSearch({ language, onNavigate }: Pick<ViewProps, 'language' | 'onNavigate'>) {
  const [query, setQuery] = useState(''), [items, setItems] = useState<SearchItem[] | null>(null), [busy, setBusy] = useState(false), [failed, setFailed] = useState(false)
  const submit = async (event: FormEvent) => {
    event.preventDefault(); setBusy(true); setFailed(false)
    try { setItems((await searchWorkspace(query.trim(), 0, new AbortController().signal)).items) } catch { setItems(null); setFailed(true) } finally { setBusy(false) }
  }
  return <section className="technical-panel" aria-label={localizedText(language, 'pairs.m_a959c1a640f4b9b6')}>
    <form className="technical-actions" onSubmit={event => void submit(event)}>
      <EnterpriseField label={localizedText(language, 'pairs.m_cb7d56f4882153fc')} htmlFor="command-search"><input id="command-search" type="search" maxLength={100} value={query} onChange={e => setQuery(e.target.value)}/></EnterpriseField>
      <Button type="submit" variant="outline" disabled={busy}>{localizedText(language, 'pairs.m_f9903f43e53b0bd3')}</Button></form>
    {failed && <p role="alert">{analytics[language].error}</p>}
    {items && (items.length ? <ul className="command-links">{items.map(i => <li key={i.kind + i.key}><Button variant="link" onClick={() => onNavigate(i.href)}>{i.kind === 'Destination' ? linkText(language, i.key) : i.label}</Button></li>)}</ul>
      : <p role="status">{localizedText(language, 'pairs.m_e42e02602849cfa4')}</p>)}
  </section>
}

// PO 23.12.2026 ("grid olmayan sayfalar"): the work queue of the command center, tug workspace, decision center and inbox is the standard
// grid: search, sortable columns, column filters, paging and View. The server order (nearest due date first) is the starting order; a
// sort the reader chooses is only a view. State words and colours stay those of the rows above: never green, OVERDUE and CRITICAL in red.
// Inbox lists the server fills with work of the caller (CommandDashboardReader: own actions, documents to acknowledge, own draft or
// returned reports, own workflow tasks, own offline conflicts). Any other list names no owner ("—").
const ownWorkSections = new Set(['own_actions', 'own_documents', 'own_reports', 'own_workflow_tasks', 'offline_conflicts'])
function QueueGrid({ rows, data, t, c, language, onNavigate }: ViewProps & { rows: CommandRow[] }) {
  const ownerText = (r: CommandRow) => ownWorkSections.has(r.section) ? c.ownerYou : '—'
  const vessels = new Map(data.vessels.map(v => [v.id, v])), vesselColumn = !data.vesselId && (data.screenId === 'mobile-task-center' || rows.some(r => r.vesselId !== null))
  const label = (r: CommandRow) => [r.reference, titleText(language, r)].filter(Boolean).join(' · ') || c.openRecord
  const vesselName = (r: CommandRow) => { const v = r.vesselId ? vessels.get(r.vesselId) : undefined; return v ? `${v.code} · ${v.name}` : data.screenId === 'mobile-task-center' ? '—' : '' }
  const stateWords = (r: CommandRow) => [rowStateText(language, r), r.severity ? severityText(language, r) : null, ...r.reasons.map(x => reasonText(language, x))].filter(Boolean).join(' · ')
  const columns: GridColumn<CommandRow>[] = [
    { key: 'record', header: c.colRecord, value: label, sortable: true, filter: { kind: 'text' }, keep: true,
      cell: r => r.href ? <Button variant="link" onClick={() => onNavigate(r.href!)}>{label(r)}</Button> : label(r) },
    { key: 'list', header: c.colList, value: r => r.section, text: r => sectionText(language, r.section), cell: r => sectionText(language, r.section), sortable: true,
      filter: occurring(rows, r => r.section, s => sectionText(language, s)) },
    ...(vesselColumn ? [{ key: 'vessel', header: t.vessel, value: vesselName, sortable: true, filter: occurring(rows, vesselName, v => v) } as GridColumn<CommandRow>] : []),
    { key: 'state', header: t.status, value: r => rowStateText(language, r), text: stateWords, sortable: true, filter: occurring(rows, r => rowStateText(language, r), w => w),
      cell: r => <><div className="technical-status"><Badge tone="neutral" data-state={r.state}>{rowStateText(language, r)}</Badge>
          {r.severity && <Badge tone={r.severity === 'CRITICAL' ? 'danger' : 'warning'}>{severityText(language, r)}</Badge>}
          {r.reasons.includes('OVERDUE') && <Badge tone="danger">{reasonText(language, 'OVERDUE')}</Badge>}</div>
        {r.reasons.some(x => x !== 'OVERDUE') && <ul className="technical-note">{r.reasons.filter(x => x !== 'OVERDUE').map(x => <li key={x}>{reasonText(language, x)}</li>)}</ul>}</> },
    { key: 'due', header: c.colDue, value: r => r.dueDate, sortable: true, text: r => r.dueDate ?? t.val_NOT_RECORDED, cell: r => r.dueDate ? <DateTimeText value={r.dueDate}/> : t.val_NOT_RECORDED },
    // QA-032: the inbox names who has the entry: the caller for the lists the server fills with the caller's own work, "—" otherwise.
    ...(data.screenId === 'mobile-task-center' ? [{ key: 'owner', header: c.colOwner, value: ownerText, sortable: true, filter: occurring(rows, ownerText, w => w) } as GridColumn<CommandRow>] : []),
    { key: 'at', header: c.colAt, value: r => r.at, sortable: true, text: r => r.at ?? t.val_NOT_RECORDED, cell: r => r.at ? <DateTimeText value={r.at}/> : t.val_NOT_RECORDED },
  ]
  return <ListGrid id="command-queue-grid" label={c.queueTitle} language={language} rows={rows} columns={columns} rowKey={r => [r.section, r.sourceId, r.reference].join()} rowLabel={label}
    onOpen={r => { if (r.href) onNavigate(r.href) }} emptyText={c.emptyList} exportName={`${data.screenId}-queue.csv`}/>
}

// The vessel choice of a vessel screen: the vessels the server returned, as the standard grid. Opening a row selects that vessel.
// The fleet screen without a vessel: one row per vessel, one column per figure. A figure the server could not read or that has no record
// is a dashed "unknown" chip, never a link in the accent colour (that read as a green "no data"); a vessel outside a figure's scope says so.
function FleetGrid({ vessels, data, t, c, onNavigate }: Pick<ViewProps, 'data' | 't' | 'c' | 'onNavigate'> & { vessels: AnalyticsVessel[] }) {
  const language = useAppLanguage()[0], cells = new Map(data.indicators.flatMap(i => i.byVessel.map(v => [i.metric.metricId + v.vesselId, v] as const)))
  const name = (v: AnalyticsVessel) => `${v.code} · ${v.name}`, kind = (k: string) => k === 'Tug' ? t.val_TUG : t.val_SHIP
  const columns: GridColumn<AnalyticsVessel>[] = [
    { key: 'vessel', header: t.vessel, value: name, sortable: true, filter: { kind: 'text' }, keep: true,
      cell: v => <Button variant="link" onClick={() => onNavigate(`/app/vessel-dashboard?vessel=${v.id}`)}>{name(v)}</Button> },
    { key: 'kind', header: c.vesselKind, value: v => v.kind, text: v => kind(v.kind), cell: v => kind(v.kind), sortable: true, filter: occurring(vessels, v => v.kind, kind) },
    ...data.indicators.map((i): GridColumn<AnalyticsVessel> => {
      const id = i.metric.metricId, header = word(t, 'metric_', id)
      return { key: 'm_' + id, header, align: 'end', sortable: true,
        value: v => { const x = cells.get(id + v.id); return x && x.state === 'VALUE' && x.value !== null ? Number(x.value) : null },
        text: v => { const x = cells.get(id + v.id); return x ? metricText(t, x) : t.notInScope },
        cell: v => { const x = cells.get(id + v.id), target = indicatorHref(id, v.id)
          if (!x) return <span className="technical-note" data-state="OUT_OF_SCOPE">{t.notInScope}</span>
          if (x.state !== 'VALUE' || x.value === null) return <Badge tone="unknown" data-state={x.state}>{metricText(t, x)}</Badge>
          return target ? <Button variant="link" data-state={x.state} aria-label={`${v.code} · ${header}: ${metricText(t, x)}`} onClick={() => onNavigate(target)}>{metricText(t, x)}</Button>
            : <span data-state={x.state}>{metricText(t, x)}</span> } }
    }),
  ]
  return <section className="technical-panel" aria-labelledby="dashboard-matrix" data-testid="fleet-grid"><h2 id="dashboard-matrix">{t.matrixTitle}</h2>
    <ListGrid id="fleet-dashboard-grid" label={t.matrixTitle} language={language} rows={vessels} columns={columns} rowKey={v => v.id} rowLabel={name}
      onOpen={v => onNavigate(`/app/vessel-dashboard?vessel=${v.id}`)} exportName="fleet-dashboard.csv"/></section>
}
