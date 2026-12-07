import { readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { describe, expect, it } from 'vitest'
import { codeText } from './code-label'
import { locales } from '../i18n'
import { hasPresentationText } from '../i18n/presentation'
import { normalizeCode } from './code-label'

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
