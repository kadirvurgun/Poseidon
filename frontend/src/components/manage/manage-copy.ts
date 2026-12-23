import { useAppLanguage, type Locale } from '../../i18n'
import { localizedCopy } from '../../i18n/messages'

// DESIGN-D6-20261206: shared words of the management and tablet patterns (Ayarlar, Parametreler, Kullanicilar, IceAktarma,
// TabletGaz, TabletRamak, Asistan, IsAkisi). Screen words stay in the screen's own catalog.
export const manageCopy = localizedCopy('DesignManage_tsx_copy')
export type ManageCopy = (typeof manageCopy)['en']
export function useManageCopy(language?: Locale): ManageCopy {
  const [current] = useAppLanguage()
  return manageCopy[language ?? current]
}
export const fillText = (template: string, values: Record<string, string | number>) =>
  Object.entries(values).reduce((s, [key, value]) => s.replace(`{{${key}}}`, () => String(value)), template)
