import { Badge, type BadgeTone } from '../components/ui/badge'
import { stateWord, type Words } from './crew-appraisal-words'

// NP-11 B: the state and the missing part, the same on both appraisal pages.
const tones: Readonly<Record<string, BadgeTone>> = { SHARED: 'warning', SUBMITTED: 'warning', ACKNOWLEDGED: 'info', APPROVED: 'info', CLOSED: 'info' }
export const Mark = ({ w, state }: { w: Words; state: string }) => <Badge tone={tones[state] ?? 'neutral'} data-status={state}>{stateWord(w, state)}</Badge>
export const Missing = ({ w, missing }: { w: Words; missing: string[] }) => missing.length === 0 ? null
  : <section aria-label={w('stillMissing')} data-testid="appraisal-missing"><h3>{w('stillMissing')}</h3><ul>{missing.map(m => <li key={m} data-missing={m}>{w('mi_' + m)}</li>)}</ul></section>
