// U-04/U-05/U-08: the last step before a generic cell or fact shows a server string. ISO instants and days become the
// reader's date/time with zone; a code the shared dictionary knows becomes its business word; a legacy fictional
// test title is translated with its fictional mark kept. Anything else is shown unchanged (an unknown code in a
// free-form value may be real data, so it is not relabelled here).
import type { ReactNode } from 'react'
import type { Locale } from '../i18n'
import { codeText, looksLikeCode } from './code-label'
import { formatDatesInText, formatMaybeDate, isIsoDay, isIsoInstant } from './datetime'
import { syntheticText } from './synthetic-text'

export function presentText(value: string, locale?: Locale): string {
  const trimmed = value.trim()
  if (isIsoInstant(trimmed) || isIsoDay(trimmed)) return formatMaybeDate(trimmed, { locale })
  if (looksLikeCode(trimmed)) { const code = codeText(trimmed, locale); if (code.known) return code.label }
  if (trimmed.startsWith('FICTIONAL')) return syntheticText(trimmed, locale)
  return /\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(value) ? formatDatesInText(value, { locale }) : value
}
export function presentValue(value: ReactNode, locale?: Locale): ReactNode {
  return typeof value === 'string' ? presentText(value, locale) : value
}
