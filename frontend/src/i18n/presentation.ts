// U-03/U-04/U-05/U-07/U-14 (PO UAT 05.12.2026): shared presentation words for dates, codes, session and request outcomes.
// Loaded synchronously for all 17 locales so a date or code is never shown raw while a lazy catalog loads.
import p_ar from './presentation/ar.json' with { type: 'json' }
import p_cs from './presentation/cs.json' with { type: 'json' }
import p_de from './presentation/de.json' with { type: 'json' }
import p_en_GB from './presentation/en-GB.json' with { type: 'json' }
import p_en from './presentation/en.json' with { type: 'json' }
import p_es from './presentation/es.json' with { type: 'json' }
import p_fi from './presentation/fi.json' with { type: 'json' }
import p_fr from './presentation/fr.json' with { type: 'json' }
import p_hi from './presentation/hi.json' with { type: 'json' }
import p_hu from './presentation/hu.json' with { type: 'json' }
import p_it from './presentation/it.json' with { type: 'json' }
import p_pt_BR from './presentation/pt-BR.json' with { type: 'json' }
import p_ru from './presentation/ru.json' with { type: 'json' }
import p_sk from './presentation/sk.json' with { type: 'json' }
import p_tr from './presentation/tr.json' with { type: 'json' }
import p_zh_Hans from './presentation/zh-Hans.json' with { type: 'json' }
import p_zh_Hant from './presentation/zh-Hant.json' with { type: 'json' }
import type { TOptions } from 'i18next'
import { i18n, isLocale, locales, registerResourceBundle, text } from './index'
import type { Locale } from './index'
import { assertCompleteCatalog } from './messages'

const resources: Record<Locale, unknown> = {
  ar: p_ar, cs: p_cs, de: p_de, 'en-GB': p_en_GB, en: p_en, es: p_es, fi: p_fi, fr: p_fr, hi: p_hi, hu: p_hu, it: p_it,
  'pt-BR': p_pt_BR, ru: p_ru, sk: p_sk, tr: p_tr, 'zh-Hans': p_zh_Hans, 'zh-Hant': p_zh_Hant,
}
for (const locale of locales) {
  const resource = resources[locale]
  // Same completeness contract as the other catalogs: one missing word must not mix languages.
  assertCompleteCatalog(resource, p_en)
  registerResourceBundle(locale, 'presentation', resource as unknown as Parameters<typeof registerResourceBundle>[2])
}

export type PresentationCatalog = typeof p_en
export function currentLocale(): Locale {
  const current = i18n.resolvedLanguage ?? i18n.language
  return isLocale(current) ? current : 'tr'
}
export function presentationText(key: string, options?: TOptions, locale: Locale = currentLocale()): string {
  return text(locale, `presentation:${key}`, options)
}
export function hasPresentationText(key: string, locale: Locale = currentLocale()): boolean {
  return i18n.exists(`presentation:${key}`, { lng: locale })
}
