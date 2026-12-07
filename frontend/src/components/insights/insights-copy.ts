import { useAppLanguage } from '../../i18n'
import { localizedCopy } from '../../i18n/messages'

// DESIGN-D5-20261206: shared words of the dashboard / analysis / report / matrix / calendar / decision / compare patterns
// (Panolar, Analiz, Raporlar, Matris, Takvim, KararKapisi, Karsilastirma). Screen words stay in the screen's own catalog.
export const insightsCopy = localizedCopy('DesignInsights_tsx_copy')
export type InsightsCopy = (typeof insightsCopy)['en']
export function useInsightsCopy(): InsightsCopy {
  const [language] = useAppLanguage()
  return insightsCopy[language]
}
export const fillText = (template: string, values: Record<string, string | number>) =>
  Object.entries(values).reduce((s, [key, value]) => s.replace(`{{${key}}}`, () => String(value)), template)
