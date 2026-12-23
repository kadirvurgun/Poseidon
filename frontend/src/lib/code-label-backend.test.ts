import { readdirSync, readFileSync } from 'node:fs'
import { join, resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { codeText } from './code-label'
import { locales } from '../i18n'
import { hasPresentationText } from '../i18n/presentation'
import { normalizeCode } from './code-label'
import { isVersionConflict } from '../product/request-problem'

// UAT3 B-09 (PO UAT 07.12.2026): "Tanımsız kod OverlapsTentativeProposal", "Credential:RequirementNotConfigured", "DefectCriticalityUnknown" and
// "UNKNOWN:SafetyEventJobLinkUnavailable" reached the screen. The tug readiness reason codes are written in these backend files and shown by
// SystemValue/CodeLabel; this test reads the files (vitest runs from frontend/) and fails when a new reason literal has no label.
const backend = (file: string) => readFileSync(resolve(process.cwd(), '../backend', file), 'utf8')
const reasonFiles = ['Poseidon.Api/TugReadinessAssessor.cs', 'Poseidon.Api/TugCrewEligibilityAdapter.cs', 'Poseidon.Api/TugCrewReadinessReader.cs',
  'Poseidon.Api/TugOperationalConflicts.cs', 'Poseidon.Api/TugPlanningEvidence.cs', 'Poseidon.Api/TugReadinessConsumer.cs', 'Poseidon.Domain/TugCrewCompetencePolicy.cs',
  'Poseidon.Domain/TugReadinessEngine.cs']
// Literals in those files that are not reasons shown to a reader (audit operation names, provenance, closed state words with their own labels).
const notReasons = new Set(['DirectoryRead', 'HumanAttested', 'DeclaredUnverified', 'UserDeclaredUnverified', 'CleanTransport', 'CrewRoleAssessment', 'RecordedTugAssignment',
  'CurrentDraftPlanGeometry', 'BoundaryTouch', 'NotDue'])
const literals = (text: string) => [...text.matchAll(/"([A-Z][a-z0-9]+(?:[A-Z][a-z0-9]+)+)"/g)].map(m => m[1])

describe('backend reason codes have labels', () => {
  it('labels every tug readiness reason literal in Turkish and English', () => {
    const missing: string[] = []
    for (const file of reasonFiles) for (const code of new Set(literals(backend(file)))) {
      if (notReasons.has(code)) continue
      for (const locale of ['tr', 'en'] as const) if (!codeText(code, locale).known) missing.push(`${file}: ${code} (${locale})`)
    }
    expect(missing).toEqual([])
  })
  it('labels the composite codes from the UAT report and the safety event categories', () => {
    for (const code of ['OverlapsTentativeProposal', 'Credential:RequirementNotConfigured', 'DefectCriticalityUnknown', 'UNKNOWN:SafetyEventJobLinkUnavailable',
      'TowageCompetence:CrewEligibilityEvaluatorUnavailable']) expect(codeText(code, 'tr').known, code).toBe(true)
    expect(codeText('Credential:RequirementNotConfigured', 'tr').label).toBe('Yeterlik belgesi: Gereksinim tanımlanmamış')
    const policy = backend('Poseidon.Domain/SafetyEventPolicy.cs')
    const categories = /Categories = \[([^\]]+)\]/.exec(policy)![1].match(/"([A-Z_]+)"/g)!.map(x => x.slice(1, -1))
    for (const category of categories) expect(codeText(category, 'tr').known, category).toBe(true)
  })
  it('has every new code in all 17 languages', () => {
    for (const locale of locales) for (const code of ['OverlapsTentativeProposal', 'RequirementNotConfigured', 'SafetyEventJobLinkUnavailable', 'Credential'])
      expect(hasPresentationText('codes.' + normalizeCode(code), locale), `${locale}/${code}`).toBe(true)
  })
})

// UAT4 (PO UAT 07.12.2026, B-08 follow-up): every business 409 code written in the backend (Fail(…409, "code"), E(409, "code"),
// Results.Problem(statusCode: 409, title: "code")) has its own sentence, so a screen never falls back to "the record changed, reload"
// or a raw code. Version conflicts (isVersionConflict) keep the reload text and need no sentence.
const sourceFiles = (dir: string): string[] => readdirSync(dir, { withFileTypes: true }).flatMap(entry => {
  const path = join(dir, entry.name)
  return entry.isDirectory() ? (['bin', 'obj', 'Migrations'].includes(entry.name) ? [] : sourceFiles(path)) : entry.name.endsWith('.cs') ? [path] : []
})
export function conflictCodes(text: string): string[] {
  const out = new Set<string>()
  for (const line of text.split(/\r?\n/)) {
    if (!/\b409\b|Status409Conflict/.test(line)) continue
    for (const m of line.matchAll(/(?:\(|,)\s*(?:StatusCodes\.Status409Conflict|409)\s*,([^;]*)|statusCode:\s*409\s*,\s*title:\s*("[a-z_]+")/g))
      for (const code of (m[1] ?? m[2]).matchAll(/"([a-z][a-z0-9_]*)"/g)) out.add(code[1])
  }
  return [...out]
}

describe('backend 409 codes have sentences', () => {
  it('finds the codes in the usual shapes', () => {
    expect(conflictCodes('return RiskOutcome.Fail(409, "rw_appeal_open");\n return await Fail(h, 409, "profile_unavailable");\n return (null,E(409,"invalid_transition"));'))
      .toEqual(['rw_appeal_open', 'profile_unavailable', 'invalid_transition'])
    expect(conflictCodes('return Results.Problem(statusCode: 409, title: "submission_blocked",')).toEqual(['submission_blocked'])
    expect(conflictCodes('return Outcome.Fail(422, "hr_rule_inactive");')).toEqual([])
  })
  it('words every business 409 code of the backend in all 17 languages', () => {
    const root = resolve(process.cwd(), '../backend'), missing: string[] = [], seen = new Set<string>()
    for (const file of sourceFiles(root)) for (const code of conflictCodes(readFileSync(file, 'utf8'))) {
      if (seen.has(code) || code === 'request_failed' || isVersionConflict(409, code)) continue
      seen.add(code)
      for (const locale of locales) if (!hasPresentationText('problem.codes.' + code, locale)) missing.push(`${file.slice(root.length + 1)}: ${code} (${locale})`)
    }
    expect(seen.size).toBeGreaterThan(150)
    expect(missing).toEqual([])
  })
})

// UX-SAFETY-GRID follow-up (16.12.2026): the reasons of the safety, certificate, towage and drydock lists are written in these files. Every code
// the server can send there has a sentence in all 17 languages.
const listFiles = ['Poseidon.Api/HighRiskWorkEndpoints.cs', 'Poseidon.Domain/HighRiskWorkPolicy.cs', 'Poseidon.Domain/ControlEvidencePolicy.cs', 'Poseidon.Domain/SurveyPlanner.cs', 'Poseidon.Domain/PreSurveyChecklist.cs',
  'Poseidon.Domain/TugDailyLogPolicy.cs', 'Poseidon.Domain/TowageExecutionPolicy.cs', 'Poseidon.Domain/DrydockPolicy.cs', 'Poseidon.Domain/RiskPolicy.cs', 'Poseidon.Api/TugOperationHistoryEndpoints.cs', 'Poseidon.Api/SafetyTugFleetLists.cs',
  'Poseidon.Domain/TowEquipmentPolicy.cs', 'Poseidon.Domain/TowagePolicy.cs']
// Audit operation names, record and authority words, and field names in those files: never sent as a reason.
const notListReasons = new Set(['DirectoryRead', 'HighRiskWorkList', 'HighRiskWorkRead', 'RISK_APPROVER', 'RiskAssessment', 'TugDraftPlan', 'TugJob', 'TugRequest', 'CertificateRead', 'CleanTransport',
  'TugOperationHistoryList', 'TugOperationHistoryRead', 'CONTROL_OWNER', 'OperationalEvent', 'TEMPLATE_COPY', 'WorkOrder', 'CONTENT_REVISED', 'RETURN_FOR_CORRECTION', 'SUBMIT_FOR_REVIEW',
  // Kinds with their own word in the copy of the screen that shows them (next_, kind_, link_).
  'COMPLETE_REQUIRED', 'OPEN_OWNER', 'RENEW_EXPIRED', 'RESOLVE_STOP', 'WAIT_SOURCE', 'CERTIFICATE_RENEWAL', 'CLASS_SURVEY', 'DEFECT_REPAIR', 'STATUTORY_SURVEY', 'SURVEY_CHECKLIST', 'WORK_ORDER',
  'AIS_OR_TIME', 'COMMS_CHECK', 'EMERGENCY_RELEASE_TEST', 'LOAD_OBSERVED', 'TOWLINE_CONNECTED', 'TOWLINE_RELEASED', 'WEATHER_OBSERVED', 'WINCH_STATE',
  'NavigationComms', 'TowHook', 'EmergencyRelease', 'FiFi',
  // Choices of the towage plan and briefing forms, worded by the towage copy.
  'CENTRE_LEAD_FORWARD', 'CENTRE_LEAD_AFT', 'PORT_BOW', 'STARBOARD_BOW', 'PORT_QUARTER', 'STARBOARD_QUARTER', 'ALONGSIDE_PORT',
  'ALONGSIDE_STARBOARD', 'TOWING_ON_LINE', 'PUSH_PULL', 'PUSHING_ONLY', 'MADE_FAST_ALONGSIDE', 'TUG_LINE', 'SHIP_LINE',
  'WIND_SPEED', 'SIGNIFICANT_WAVE_HEIGHT', 'SPEED_THROUGH_WATER', 'MIN_BOLLARD_PULL_MARGIN', 'TUG_PROPULSION_LOSS', 'SHIP_PROPULSION_OR_STEERING_LOSS', 'TOWLINE_PARTING',
  'COMMUNICATION_LOSS', 'GIRTING_OR_CAPSIZE_RISK', 'LIMITS_EXCEEDED', 'PERSON_OVERBOARD', 'FIRE_OR_FLOODING', 'DECK_CREW', 'NOT_VERIFIED'])
const codeLiterals = (text: string) => [...text.matchAll(/"([A-Z][a-z0-9]+(?:[A-Z][a-z0-9]+)+|[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+)"/g)].map(m => m[1])
describe('reasons of the safety, certificate and tug lists', () => {
  it('words every reason literal in all 17 languages', () => {
    const missing = new Set<string>()
    for (const file of listFiles) for (const code of new Set(codeLiterals(backend(file)))) if (!notListReasons.has(code))
      for (const locale of locales) if (!codeText(code, locale).known) missing.add(`${file}: ${code}`)
    expect([...missing]).toEqual([])
  })
})

// PO6-C (PO UAT 23.12.2026): MAINTENANCE_REVIEW_REQUIRED, DEFECT_LIFECYCLE_NOT_STARTED, SOURCE_WITHHELD, THRESHOLD_UNSET, VERBATIM_TRANSCRIPT and
// ABLE_SEAFARER_DECK reached the chief engineer, vessel, PSC, pilot, UAT and voice screens raw. The codes the command dashboards, the PMS command
// centre, the metric contracts, the pilot/UAT gate and the voice draft rules can send are written in these files; each has a label in all 17 languages.
const po6cFiles = ['Poseidon.Domain/CommandDashboards.cs', 'Poseidon.Api/CommandDashboardReader.cs', 'Poseidon.Api/CommandDashboardComplianceSections.cs',
  'Poseidon.Api/CommandDashboardCrewSections.cs', 'Poseidon.Api/CommandDashboardIntegrationSections.cs', 'Poseidon.Api/CommandDashboardCyberSections.cs',
  'Poseidon.Api/CommandDashboardShipRecordSections.cs', 'Poseidon.Api/CommandDashboardPlatformSections.cs', 'Poseidon.Domain/PmsCommandCenterPolicy.cs',
  'Poseidon.Api/PmsCommandCenterSources.cs', 'Poseidon.Domain/MetricContract.cs', 'Poseidon.Domain/PilotGateEngine.cs', 'Poseidon.Domain/VoiceEventDraftPolicy.cs']
// The page scope (VESSEL_OPTIONAL), the voice draft schema id, and two reasons the dashboard words itself (reasonText: ASSESSMENT_OUTDATED, FIELDS_UNREADABLE).
const po6cNotReasons = new Set(['VESSEL_OPTIONAL', 'POSEIDON_VOICE_EVENT_DRAFT_V1', 'ASSESSMENT_OUTDATED', 'FIELDS_UNREADABLE'])
// A code also has its word when the copy of the screen that shows it has a key ending in _CODE (why_, row_, state_ of the dashboard; et_, loc_, rr_ of the voice draft).
const screenCopy = JSON.parse(readFileSync(resolve(process.cwd(), 'src/i18n/messages/en.json'), 'utf8')).copies as Record<string, Record<string, unknown>>
const screenPrefixes: Record<string, readonly string[]> = { CommandDashboard_tsx_copy: ['why_', 'row_', 'state_'], S9Wpc_tsx_copy: ['et_', 'loc_', 'rr_', 'vo_', 'fo_', 'hint_'] }
const screenWords = new Set(Object.entries(screenPrefixes).flatMap(([name, prefixes]) => Object.keys(screenCopy[name]).flatMap(key => prefixes.filter(p => key.startsWith(p)).map(p => key.slice(p.length)))))
const upperCodes = (text: string) => [...text.matchAll(/"([A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+)"/g)].map(m => m[1])
describe('PO6-C codes of the dashboards, PMS, metrics, pilot gate and voice drafts', () => {
  it('labels every code literal in all 17 languages', () => {
    const missing = new Set<string>()
    for (const file of po6cFiles) for (const code of new Set(upperCodes(backend(file)))) if (!po6cNotReasons.has(code) && !screenWords.has(code))
      for (const locale of locales) if (!codeText(code, locale).known) missing.add(`${file}: ${code}`)
    expect([...missing]).toEqual([])
  })
  it('labels the codes named in the UAT report and the crew positions', () => {
    for (const code of ['MAINTENANCE_REVIEW_REQUIRED', 'DEFECT_LIFECYCLE_NOT_STARTED', 'SOURCE_WITHHELD', 'THRESHOLD_UNSET', 'VERBATIM_TRANSCRIPT', 'ABLE_SEAFARER_DECK',
      'TUG_ENGINEER', 'CHIEF_ENGINEER', 'CLOCK', 'SERVICE_PROVIDER', 'MEASUREMENT_VALUE'])
      for (const locale of locales) expect(codeText(code, locale).known, `${locale}/${code}`).toBe(true)
    expect(codeText('MAINTENANCE_REVIEW_REQUIRED', 'tr').label).toBe('Bakım incelemesi gerekli')
  })
})
