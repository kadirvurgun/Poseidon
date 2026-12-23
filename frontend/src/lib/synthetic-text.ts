// U-08 (PO UAT 05.12.2026, B-06/E-07): synthetic (fictional) test records seeded before the Turkish fixture texts keep
// their stored, hashed English titles. The display translates the known legacy titles and the FICTIONAL mark into the
// reader's language; the fictional and unverified nature is always kept visible.
import type { Locale } from '../i18n'
import { currentLocale, presentationText } from '../i18n/presentation'
import { isSeedText, seedText } from './seed-text'

const known: Record<string, string> = {
  'FICTIONAL training source — unverified': 'synthetic.trainingSource',
  'FICTIONAL preparation example': 'synthetic.preparationExample',
  'FICTIONAL incomplete Control draft': 'synthetic.incompleteControl',
  'FICTIONAL incomplete control draft': 'synthetic.incompleteControl',
  'FICTIONAL control draft': 'synthetic.incompleteControl',
  'FICTIONAL incomplete Evidence draft': 'synthetic.incompleteEvidence',
}
/** True when the text carries the fictional mark (any locale). */
export const isSyntheticText = (value: string) => /^(FICTIONAL|KURGUSAL)\b/.test(value.trim())
export function syntheticText(value: string, locale: Locale = currentLocale()): string {
  const trimmed = value.trim(), key = known[trimmed]
  if (key) return presentationText(key, undefined, locale)
  // Other legacy fictional titles: the mark is translated, the rest is the stored test text.
  if (/^FICTIONAL[\s-]/.test(trimmed) && !/^FICTIONAL-[A-Z0-9-]+$/.test(trimmed)) return presentationText('synthetic.marker', undefined, locale) + trimmed.slice('FICTIONAL'.length)
  return value
}
/** A record title for display: a legacy fictional title is translated, every other title is shown as written. */
export function presentTitle<T extends string | null | undefined>(value: T): T {
  // PO6-C: a known synthetic example rule text is shown in the reader's language first.
  if (isSeedText(value)) return seedText(value)
  return (typeof value === 'string' && value.startsWith('FICTIONAL') ? syntheticText(value) : value) as T
}
