import { localizedText } from '../i18n/messages'
import { useAppLanguage } from '../i18n'
import { DateTimeText } from './DateTimeText'

// UAT2 T35 (07.12.2026): the preparer found the return reason only inside the closed revision history. A returned record
// now opens with the latest return reason, who returned it and when, above the record.
export type ReturnEvent = { state: string; reason: string | null; savedAt: string; actorId: string }
function latestReturn<T extends ReturnEvent>(state: string, history: readonly T[]): T | null {
  if (state !== 'RETURNED') return null
  return [...history].sort((a, b) => Date.parse(b.savedAt) - Date.parse(a.savedAt)).find(e => e.state === 'RETURNED' && !!e.reason?.trim()) ?? null
}
export function ReturnedNotice({ state, history, person }: { state: string; history: readonly ReturnEvent[]; person: (actorId: string) => string }) {
  const [language] = useAppLanguage(), event = latestReturn(state, history)
  if (!event?.reason) return null
  return <div role="alert" className="risk-note" data-state="returned">
    <p><strong>{localizedText(language, 'pairs.m_89c5b80bce8a8205')}</strong></p>
    <p>{localizedText(language, 'pairs.m_3263fac4f3178ee0')}: <bdi>{event.reason}</bdi></p>
    <p><small>{person(event.actorId)} · <DateTimeText value={event.savedAt}/></small></p>
  </div>
}
