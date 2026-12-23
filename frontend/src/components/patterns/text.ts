import type { TOptions } from 'i18next'
import { useAppLanguage, type Locale } from '../../i18n'
import { presentationText } from '../../i18n/presentation'

// DESIGN-D2-20261206: the pattern words live in the synchronous presentation catalog (17 locales), so a table toolbar
// or step list never shows a raw key while a lazy screen catalog loads.
export const patternText = (key: string, options?: TOptions, locale?: Locale) => presentationText('pattern.' + key, options, locale)
export function usePatternText(language?: Locale) {
  const [current] = useAppLanguage(), locale = language ?? current
  return (key: string, options?: TOptions) => patternText(key, options, locale)
}
