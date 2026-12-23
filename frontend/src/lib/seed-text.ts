// PO6-C (PO UAT 23.12.2026): texts the server keeps in English because they are part of a published plan or an
// example rule set shown in the reader's language. The stored text stays the source of truth: a translation is shown only
// for a known plan id or an exact known example text, and any other text is shown as written.
import type { Locale } from '../i18n'
import { currentLocale, hasPresentationText, presentationText } from '../i18n/presentation'

import enCatalog from '../i18n/presentation/en.json' with { type: 'json' }

// The English example texts of the synthetic company rules (CompanyRuleFixtures.cs) mapped to their catalog key.
const seedKeys = new Map(Object.entries(enCatalog.seed).map(([key, text]) => [text, 'seed.' + key]))
/** A stored example rule text in the reader's language when it is one of the known synthetic examples, else as written. */
export function seedText<T extends string | null | undefined>(value: T, locale: Locale = currentLocale()): T {
  if (typeof value !== 'string') return value
  const key = seedKeys.get(value.trim())
  return (key ? presentationText(key, undefined, locale) : value) as T
}
/** True when a stored text is a known synthetic example text (so the reader sees a translation, not the stored English). */
export const isSeedText = (value: string | null | undefined) => typeof value === 'string' && seedKeys.has(value.trim())

// The English journey and pass proof of each role UAT scenario as PilotGateEngine.cs writes them (po6c-language.test compares them).
// A translation is shown only while the stored text is still this text, so a changed scenario is never shown with an old translation.
const scenarioSources: Readonly<Record<string, readonly [journey: string, passProof: string]>> = {
  'S-UAT-01': ["Vessel onboarding", "Profile completeness and applicability review"],
  'S-UAT-02': ["Crew eligibility", "Expired/unverified credential cannot yield ELIGIBLE"],
  'S-UAT-03': ["PMS/defect", "Critical defect requires safeguard/evidence/verification"],
  'S-UAT-04': ["Departure", "Critical blocker visible before Master sign-off"],
  'S-UAT-05': ["Offline", "Supported shipboard record survives disconnect/reconnect"],
  'S-UAT-06': ["Audit", "Requirement→evidence→verification→decision trace is retrievable"],
  'T-UAT-01': ["Job intake", "New job created with vessel/type/time/area/priority"],
  'T-UAT-02': ["Assignment", "BP + overlap + crew/equipment/PMS/certificate checks visible"],
  'T-UAT-03': ["Readiness", "Critical equipment/crew gap prevents READY"],
  'T-UAT-04': ["Towage plan", "Configuration/SWL/BP/limits/comms/emergency/contingency controlled"],
  'T-UAT-05': ["Risk & briefing", "Hazards/barriers/stop-work + participant acknowledgement"],
  'T-UAT-06': ["Master release", "Shore assignment cannot bypass onboard safety decision"],
  'T-UAT-07': ["Execution", "Start/suspend/abort/complete + towline/comms/evidence lineage"],
  'T-UAT-08': ["Offline", "Job/briefing/execution/log sync without data loss; conflict explicit"],
  'T-UAT-09': ["History", "Completed job evidence searchable in daily/history"],
  'T-UAT-10': ["Mode switch", "Ship and Tug Today/menus change with selected context"],
}
/** The journey or pass proof of a role UAT scenario in the reader's language, or the stored text when it is not the known source text. */
export function scenarioText(id: string, field: 'journey' | 'passProof', stored: string, locale: Locale = currentLocale()): string {
  const source = scenarioSources[id], key = `uatScenario.${id.replace(/-/g, '_')}.${field}`
  return source && source[field === 'journey' ? 0 : 1] === stored && hasPresentationText(key, locale) ? presentationText(key, undefined, locale) : stored
}
export const scenarioSourceTexts = scenarioSources

/** The topic of a regulatory plan item (RegulatoryPlan.cs) in the reader's language while the stored topic is the known English
 * topic of that id (the English catalog keeps the source text); any other topic is shown as stored. */
export function planTopic(id: string, topic: string, locale: Locale = currentLocale()): string {
  const key = 'regPlan.' + id.replace(/\./g, '_')
  return hasPresentationText(key, 'en') && presentationText(key, undefined, 'en') === topic ? presentationText(key, undefined, locale) : topic
}
