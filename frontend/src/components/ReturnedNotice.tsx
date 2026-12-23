import { localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { DateTimeText } from './DateTimeText'
import { presentationText } from '../i18n/presentation'

// UAT2 T35 (07.12.2026): the preparer found the return reason only inside the closed revision history. A returned record
// now opens with the latest return reason, who returned it and when, above the record.
export type ReturnEvent = { state: string; reason: string | null; savedAt: string; actorId: string }
function latestReturn<T extends ReturnEvent>(state: string, history: readonly T[]): T | null {
  if (state !== 'RETURNED') return null
  return [...history].sort((a, b) => Date.parse(b.savedAt) - Date.parse(a.savedAt)).find(e => e.state === 'RETURNED' && !!e.reason?.trim()) ?? null
}
// UAT5 T36: after the preparer saves a correction the record is still RETURNED until it is submitted again. Any history entry later than the
// return (an edit) means "edited, not yet resubmitted"; the state itself stays the server's.
function editedSinceReturn(state: string, history: readonly ReturnEvent[]): boolean {
  const event = latestReturn(state, history)
  return !!event && history.some(e => Date.parse(e.savedAt) > Date.parse(event.savedAt))
}
export function ReturnedNotice({ state, history, person }: { state: string; history: readonly ReturnEvent[]; person: (actorId: string) => string }) {
  const [language] = useAppLanguage(), event = latestReturn(state, history), edited = editedSinceReturn(state, history)
  if (!event?.reason) return null
  return <div role="alert" className="risk-note" data-state={edited ? 'returned-edited' : 'returned'}>
    <p><strong>{localizedText(language, 'pairs.m_89c5b80bce8a8205')}</strong></p>
    {edited && <p data-testid="returned-edited"><strong>{presentationText('returned.editedPending', undefined, language)}</strong> Â· {presentationText('returned.editedHint', undefined, language)}</p>}
    <p>{localizedText(language, 'pairs.m_3263fac4f3178ee0')}: <bdi>{event.reason}</bdi></p>
    <p><small>{person(event.actorId)} · <DateTimeText value={event.savedAt}/></small></p>
  </div>
}
