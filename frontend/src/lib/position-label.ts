import type { Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'

// PO6-D (PO UAT 23.12.2026: "ABLE_SEAFARER_DECK gibi pozisyon kodları"): a person's label from the server reads
// "name · POSITION_CODE · rank · from". The position code and an English rank name are shown in the reader's words; a code the
// dictionary does not know stays as written (it may be a customer's own position), and nothing else of the label is changed.
const names = localizedCopy('PositionNames_copy')
type Names = Record<string, string>
/** The readable name of one position code or English rank name, or null when it is not a known position. */
export function positionLabel(value: string, language: Locale): string | null {
  const en = names.en as Names, own = names[language] as Names, text = value.trim()
  if (Object.hasOwn(en, text)) return own[text] ?? en[text]
  const code = Object.keys(en).find(key => en[key].toLowerCase() === text.toLowerCase())
  return code ? own[code] ?? en[code] : null
}
/** A " · " separated label with its position parts in the reader's words; the same name twice in a row is shown once. */
export function readablePositions(label: string, language: Locale): string {
  const parts = label.split(' · ').map(part => positionLabel(part, language) ?? part)
  return parts.filter((part, index) => index === 0 || part !== parts[index - 1]).join(' · ')
}
