import type { Locale } from '../i18n'

// UXF-08 (user feedback 21.12.2026): definition texts carry a Turkish wording and an optional English one (BilingualTextField).
// Grids and record pages show the wording of the screen language: Turkish screens the Turkish text; every other screen language the
// English text when one is recorded (the field pair is always Turkish + English, see BilingualTextField), otherwise the Turkish text.
// The server never derives one wording from the other, so an empty English wording is "not recorded", never a translation.
export function localizedText(language: Locale, tr: string | null | undefined, en: string | null | undefined): string {
  const english = en?.trim()
  return language !== 'tr' && english ? english : (tr ?? '')
}

// Nullable variant for optional texts (description, notes): null when neither wording is recorded.
export function localizedOptionalText(language: Locale, tr: string | null | undefined, en: string | null | undefined): string | null {
  const text = localizedText(language, tr, en)
  return text.trim() ? text : null
}

// Label of the English wording on record pages ("Ad – İngilizce karşılığı").
export const englishWordingLabel = (language: Locale, label: string) => `${label} – ${language === 'tr' ? 'İngilizce karşılığı' : 'English wording'}`
