// PO6-C (PO UAT 23.12.2026): crew positions were shown as "TUG_ENGINEER · Chief Engineer" — the record code of the position and
// the English rank text of the synthetic master data. A position the shared dictionary knows is shown in its business word, and a
// rank written as a known rank ("Chief Engineer") in the reader's language beside it; a company's own rank text is shown as written.
// A position code without a word is never shown bare. The stored values are never changed.
import type { Locale } from '../i18n'
import { currentLocale } from '../i18n/presentation'
import { codeLabel, codeText } from './code-label'

/** The reader's words for one crew role: the position and the rank when it adds something, never a bare record code. */
export function crewRoleText(position: string | null | undefined, rank?: string | null, locale: Locale = currentLocale()): string {
  const code = position?.trim() ?? '', title = rank?.trim() ?? ''
  const known = code ? codeText(code, locale) : null
  const rankWord = title ? (codeText(title, locale).known ? codeText(title, locale).label : title) : ''
  const positionWord = known?.known ? known.label : code ? (rankWord ? '' : codeLabel(code, locale)) : ''
  return [positionWord, rankWord].filter((word, n, all) => word && all.indexOf(word) === n).join(' · ')
}
