import { localizedText } from '../i18n/messages'
import { type Locale } from '../i18n'
import { isGuid } from './identifiers'
import { ReadinessChangePanel } from './ReadinessChangePanel'

// NP-01 QA5 (dead end): a profile fact that one person attested and that makes a rule not apply waits for a second person (REGULATORY_FACT).
// The attested facts that an authoritative evaluation pinned each get their ReadinessChangePanel here; where the evaluation says
// ATTESTATION_WAITS_FOR_SECOND_PERSON, a link leads to them. A panel shows nothing while its fact does not wait.
export function attestedIds(snapshot: unknown): string[] {
  const q = snapshot && typeof snapshot === 'object' ? (snapshot as { qualifications?: unknown }).qualifications : undefined
  return Array.isArray(q) ? [...new Set(q.map(x => x && typeof x === 'object' ? (x as { attestationId?: unknown }).attestationId : null).filter((id): id is string => isGuid(id)))] : []
}

export function AttestedFacts({ vessel, snapshot, waiting, language }: { vessel: string; snapshot: unknown; waiting: boolean; language: Locale }) {
  const id = `attested-facts-${vessel}`, ids = attestedIds(snapshot)
  if (ids.length === 0) return null
  return <>
    {waiting && <p><a href={`#${id}`}>{localizedText(language, 'copies.ReadinessChange_tsx_copy.openFact')}</a></p>}
    <div id={id}>{ids.map(fact => <ReadinessChangePanel key={fact} vessel={vessel} kind="REGULATORY_FACT" id={fact} language={language}/>)}</div>
  </>
}
