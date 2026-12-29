// U-05 (PO UAT 05.12.2026, B-04): one dictionary from system codes to business words, 17 languages, Turkish first.
// The code itself is never changed or lost: callers keep it in commands and source pins, and the display keeps it
// as secondary technical detail. QA-017 (UAT 29.12.2026: "10 kez 'Bu kod için açıklama yok'"): an unknown code is shown as its own words
// ("ROLE_NOT_COVERED" → "Role not covered", "DeferredSource" → "Deferred source"), marked unknown, never as a sentence that says nothing.
import type { Locale } from '../i18n'
import { currentLocale, hasPresentationText, presentationText } from '../i18n/presentation'

export type CodeText = { code: string; label: string; known: boolean }

/** "EquipmentRoleMissing" → "EQUIPMENT_ROLE_MISSING", "no-go" → "NO_GO", "daily.deck.review" → "DAILY_DECK_REVIEW". */
export function normalizeCode(code: string): string {
  return code.trim().replace(/([a-z0-9])([A-Z])/g, '$1_$2').replace(/[\s.-]+/g, '_').toUpperCase()
}
const acronyms = new Set(['UAT', 'SOF', 'PSC', 'ISM', 'ISPS', 'MFA', 'API', 'ID', 'AIS', 'VDR', 'PMS', 'SMS', 'MLC', 'STCW', 'IMO', 'ROB', 'PTW', 'HR', 'KPI', 'CSV', 'PDF',
  'URL', 'UTC', 'GDPR', 'SIRE', 'OCIMF', 'IACS', 'DPA', 'ECDIS', 'CO2', 'P0', 'IT', 'OT', 'QA', 'ERP', 'IDP', 'MOC', 'JSA', 'HSE', 'ETA', 'ETD', 'GPS', 'LNG', 'LPG', 'IMDG'])
/** The words of a code the dictionary does not know: "ROLE_NOT_COVERED" → "Role not covered", "UatRecords" → "UAT records". */
export function humanizeCode(code: string): string {
  const words = normalizeCode(code).split('_').filter(Boolean)
  return words.map((w, i) => acronyms.has(w) ? w : i === 0 ? w.charAt(0) + w.slice(1).toLowerCase() : w.toLowerCase()).join(' ')
}
const plain = (code: string) => /^[A-Za-z][A-Za-z0-9_.\s-]*$/.test(code)
function single(code: string, locale: Locale): string | null {
  const key = 'codes.' + normalizeCode(code)
  return /^codes\.[A-Z][A-Z0-9_]*$/.test(key) && hasPresentationText(key, locale) ? presentationText(key, undefined, locale) : null
}
/**
 * Resolves a code, including the composite forms the server writes:
 * "Winch:EquipmentRoleMissing" → "Towing winch: Equipment record missing"; "MaintenancePlan r1" → "Maintenance plan · rev. 1".
 */
export function codeText(code: string | null | undefined, locale: Locale = currentLocale()): CodeText {
  const raw = (code ?? '').trim()
  if (!raw) return { code: raw, label: presentationText('code.unknown', undefined, locale), known: false }
  const direct = single(raw, locale)
  if (direct) return { code: raw, label: direct, known: true }
  const revision = /^(.+?)\s+r(\d+)$/.exec(raw)
  if (revision) {
    const head = codeText(revision[1], locale)
    if (head.known) return { code: raw, label: `${head.label} · ${presentationText('code.revision', { n: revision[2] }, locale)}`, known: true }
  }
  if (raw.includes(':')) {
    const parts = raw.split(':').map(part => single(part, locale))
    if (parts.every(Boolean)) return { code: raw, label: parts.join(': '), known: true }
    // A known head with an unknown detail ("ROLE_NOT_COVERED:CHIEF_ENGINEER", "SCENARIO_NOT_EXECUTED:S-12"): the known words and the detail as written.
    if (parts[0]) return { code: raw, label: raw.split(':').map((part, i) => parts[i] ?? (plain(part) ? humanizeCode(part) : part)).join(': '), known: false }
  }
  return { code: raw, label: plain(raw) && /[A-Za-z]/.test(raw) ? humanizeCode(raw) : presentationText('code.unknown', undefined, locale), known: false }
}
/** The label only; an unknown code reads as its own words (QA-017), or "No explanation … (CODE)" when it has none (a hash, a number). */
export function codeLabel(code: string | null | undefined, locale: Locale = currentLocale()): string {
  const value = codeText(code, locale)
  return value.known || !value.code || value.label !== presentationText('code.unknown', undefined, locale) ? value.label : `${value.label} (${value.code})`
}
/** True when the text looks like a machine code (UPPER_SNAKE, PascalCase pair or composite) rather than prose. */
export function looksLikeCode(value: string): boolean {
  return /^[A-Z][A-Z0-9]*(?:_[A-Z0-9]+)+$/.test(value) || /^[A-Z][A-Za-z0-9]+:[A-Z][A-Za-z0-9]+$/.test(value) || /^[A-Z][a-z]+(?:[A-Z][a-z0-9]+)+(?:\s+r\d+)?$/.test(value)
}
/**
 * PO6-C (PO UAT 23.12.2026, "ham kod"): the last step for a server code that the owning module's copy did not name. The shared
 * dictionary word when it knows the code; a code-shaped value it does not know is marked ("No explanation … (CODE)") instead of
 * being printed raw; free text (a name, a sentence) is returned unchanged.
 */
export function codeWord(value: string, locale: Locale = currentLocale()): string {
  const trimmed = value.trim(), code = codeText(trimmed, locale)
  return code.known ? code.label : looksLikeCode(trimmed) ? codeLabel(trimmed, locale) : value
}
/** "DATE_EXPLICIT+CLOCK" → "Date written in the note + Time of day from the note"; every part through codeWord. */
export function compositeCodeWord(value: string, locale: Locale = currentLocale()): string {
  return value.split('+').map(part => codeWord(part, locale)).join(' + ')
}
/** The business word when the dictionary knows the code; otherwise the value unchanged (for fields that may hold free text). */
export function knownCodeOr(value: string, locale: Locale = currentLocale()): string {
  const code = codeText(value, locale)
  return code.known ? code.label : value
}
