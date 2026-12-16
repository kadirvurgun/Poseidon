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
  'CurrentDraftPlanGeometry', 'BoundaryTouch', 'NotDue', 'MaintenanceSave'])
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
