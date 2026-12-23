// PO6-C (PO UAT 23.12.2026): crew positions were shown as "TUG_ENGINEER · Chief Engineer" — the record code of the position and
// the English rank text of the synthetic master data. A position the shared dictionary knows is shown in its business word; a
// rank written as a known rank ("Chief Engineer") is shown in the reader's language; any other value (a company's own position
// code or rank text) is shown as written. The stored code is never changed.
import type { Locale } from '../i18n'
import { currentLocale } from '../i18n/presentation'
import { codeText } from './code-label'

/** The reader's words for one crew role: the known position, else the rank, else the position as written. */
export function crewRoleText(position: string | null | undefined, rank?: string | null, locale: Locale = currentLocale()): string {
  const code = position?.trim() ?? '', title = rank?.trim() ?? ''
  const known = code ? codeText(code, locale) : null
  if (known?.known) return known.label
  if (title) { const word = codeText(title, locale); return word.known ? word.label : code ? `${title} (${code})` : title }
  return code
}
