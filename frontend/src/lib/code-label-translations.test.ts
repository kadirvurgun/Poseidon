import { describe, expect, it } from 'vitest'
import { codeText } from './code-label'
import { locales } from '../i18n'

// Legacy code/status catalog (U-05): the `codes` section of src/i18n/presentation/<locale>.json, read by codeText().
// A non-English value equal to the English one is an untranslated label (German "Review required" was one), unless the
// key is on the small allow-list below. en-GB is English and is not checked.
const catalogs = import.meta.glob<{ codes: Record<string, string> }>('../i18n/presentation/*.json', { eager: true, import: 'default' })
const catalog = (locale: string) => catalogs[`../i18n/presentation/${locale}.json`]?.codes

// Identical in every language by design: units and symbols, and a role abbreviation used as-is on board.
const sameEverywhere = new Set(['PSI', 'CEL', 'KEL', 'BAR', 'KPA', 'MPA', 'MM_S', 'RPM', 'DPA_HSEQ'])
// The correct word of that language is spelled like the English one.
const sameInLocale: Record<string, readonly string[]> = {
  cs: ['STRING'], // Text
  sk: ['STRING'], // Text
  de: ['STRING', 'NAVIGATION', 'POSITION_ID', 'SYSTEM', 'WIND', 'FENDER', 'SOFTWARE'], // Text, Navigation, Position, System, Wind, Fender, Software
  es: ['SOFTWARE'], // Software
  it: ['SOFTWARE'], // Software
  'pt-BR': ['SOFTWARE'], // Software
  fr: ['NAVIGATION', 'MAINTENANCE', 'AUTHORING_CORRECTION', 'INCIDENT', 'ACCIDENT', 'FATIGUE'], // Navigation, Maintenance, Correction, Incident, Accident, Fatigue
}
const allowed = (locale: string, key: string) => sameEverywhere.has(key) || (sameInLocale[locale]?.includes(key) ?? false)
const translated = locales.filter(locale => locale !== 'en' && locale !== 'en-GB')

describe('legacy code/status catalog translations', () => {
  it('has a catalog for every offered language', () => {
    for (const locale of locales) expect(catalog(locale), locale).toBeDefined()
  })
  it('leaves no English label in a non-English language outside the allow-list', () => {
    const english = catalog('en')!
    const untranslated = translated.flatMap(locale => Object.entries(catalog(locale)!)
      .filter(([key, value]) => value === english[key] && !allowed(locale, key)).map(([key]) => `${locale}/${key}`))
    expect(untranslated).toEqual([])
  })
  it('keeps the allow-list honest: every allowed entry is still identical to English', () => {
    const english = catalog('en')!
    const stale = translated.flatMap(locale => Object.keys(english)
      .filter(key => allowed(locale, key) && catalog(locale)![key] !== undefined && catalog(locale)![key] !== english[key] && !sameEverywhere.has(key)).map(key => `${locale}/${key}`))
    expect(stale).toEqual([])
  })
  it('reads the reported German status in German', () => {
    expect(codeText('REVIEW_REQUIRED', 'de').label).toBe('Prüfung erforderlich')
    expect(codeText('NEAR_MISS', 'fr').label).toBe('Quasi-accident')
    expect(codeText('REVIEW_REQUIRED', 'en').label).toBe('Review required')
  })
})
