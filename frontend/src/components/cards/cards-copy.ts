import { localizedCopy } from '../../i18n/messages'

// DESIGN-WAVE3-20261206: shared words of the card patterns (EntityCard, HeroTaskCard, TaskQueue, FleetList,
// Timeline/ShiftHeader, ColumnBoard). Screen words stay in the screen's own catalog.
export const cardsCopy = localizedCopy('DesignCards_tsx_copy')
export type CardsCopy = (typeof cardsCopy)['en']

/** Two or three capital letters for a monogram tile; never a raw id. An empty name gives a neutral mark. */
export function monogram(name: string | null | undefined, letters = 2): string {
  const words = (name ?? '').normalize('NFC').replace(/[^\p{L}\p{N}\s-]/gu, ' ').split(/[\s-]+/).filter(Boolean)
  if (!words.length) return '·'
  const first = words.length >= 2 ? words.slice(0, letters).map(w => Array.from(w)[0]) : Array.from(words[0]).slice(0, letters)
  return first.join('').toLocaleUpperCase()
}
