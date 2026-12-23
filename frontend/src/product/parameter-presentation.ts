// U-06 (PO UAT 05.12.2026, B-05/K-07): the tenant configuration screen speaks business language. Internal analysis
// file names, parameter keys and selector field names are technical detail: the screen shows a readable title and
// keeps the exact value for the folded "Technical details" part and the title attribute.
import type { Locale } from '../i18n'
import { codeText } from '../lib/code-label'

// The analysis file names are ASCII; the readable title restores the Turkish letters of the words they use.
const turkish: Record<string, string> = {
  Yonetimi: 'Yönetimi', Murettebat: 'Mürettebat', Egitim: 'Eğitim', Kontrollu: 'Kontrollü', Dokuman: 'Doküman', Kanit: 'Kanıt',
  Sozlesmeleri: 'Sözleşmeleri', Islem: 'İşlem', Sirket: 'Şirket', Sikayet: 'Şikâyet', Goreve: 'Göreve', Calisma: 'Çalışma',
  Donatim: 'Donatım', Birlesik: 'Birleşik', Aksiyonlari: 'Aksiyonları', Uygunsuzluk: 'Uygunsuzluk', Guvenlik: 'Güvenlik', Gozetim: 'Gözetim',
  Sefer: 'Sefer', Bakim: 'Bakım', Ogrenme: 'Öğrenme', Iletisim: 'İletişim', Degisiklik: 'Değişiklik', Surec: 'Süreç', Surecleri: 'Süreçleri',
  Siber: 'Siber', Gemi: 'Gemi', Uyum: 'Uyum', Saglik: 'Sağlık', Cevre: 'Çevre', Olay: 'Olay', Ogrenimi: 'Öğrenimi', Yonetim: 'Yönetim',
  Denetim: 'Denetim', Hazirlik: 'Hazırlık', Kalkis: 'Kalkış', Romorkor: 'Römorkör', Operasyon: 'Operasyon', Kayit: 'Kayıt', Kayitlari: 'Kayıtları',
}
/** "52.01_POSEIDON_HR_Personel_..._Tam_Analiz_Rev6(1).docx" → "HR Personel ... Yönetimi". */
export function documentTitle(file: string | null | undefined): string | null {
  if (!file) return null
  const words = file.replace(/\.[a-z]+$/i, '').replace(/\(\d+\)/g, '').replace(/^\d+(?:\.\d+)*_/, '').replace(/^POSEIDON_/i, '')
    .replace(/_(Tam_Analiz|Birlesik_Analiz|Analizi?|TR|Rev\d+)(?=_|$).*$/i, '').split('_').filter(Boolean)
  const title = words.map(word => turkish[word] ?? word).join(' ').trim()
  return title || null
}
const humanize = (name: string) => name.replace(/Id$/, '').replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/[._]+/g, ' ').trim().toLowerCase()
/** A selector field name ("jurisdictionId") in business words; an unlisted one is spelled out, never shown as "Undefined code". */
export function selectorLabel(name: string, locale?: Locale): string {
  const code = codeText(name, locale)
  if (code.known) return code.label
  const words = humanize(name)
  return words ? words[0].toLocaleUpperCase(locale) + words.slice(1) : name
}
/** "hr.organization.max_depth" → "Organization › Max depth" (the area prefix is already the owner column). */
export function parameterTitle(key: string): string {
  const parts = key.split('.').map(part => part.replace(/_/g, ' ').trim()).filter(Boolean)
  const shown = parts.length > 1 ? parts.slice(1) : parts
  return shown.map(part => part[0].toUpperCase() + part.slice(1)).join(' › ')
}
