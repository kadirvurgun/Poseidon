import type { Locale } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { formatMaybeDate } from '../lib/datetime'

// The closed values of an equipment record and a maintenance plan in the words their forms use. An older value outside the list was typed by a
// person: it stays as written and never becomes one of the list.
const pms = localizedCopy('PmsWorkspace_tsx_copy')
const triggers: Readonly<Record<string, string>> = { Calendar: 'pairs.m_74edb9597529c78a', Meter: 'pairs.m_896af24280cadb66', Condition: 'pairs.m_6867907ad1d51eb8' }
export const planTriggers = Object.keys(triggers)
export const triggerName = (value: string, language: Locale) => Object.hasOwn(triggers, value) ? localizedText(language, triggers[value]) : value
export const criticalityName = (value: string, language: Locale) => { const words = pms[language] as Readonly<Record<string, string>>, key = 'crit_' + value.trim().toUpperCase(); return Object.hasOwn(words, key) ? words[key] : value }
/** A value of assetFields or planFields as a person reads it; a day or an instant in the form of the language. */
export const technicalValue = (key: string, value: string | null | undefined, language: Locale): string | null => value === null || value === undefined ? null
  : key === 'criticality' ? criticalityName(value, language) : key === 'triggerType' ? triggerName(value, language) : formatMaybeDate(value, { locale: language })
