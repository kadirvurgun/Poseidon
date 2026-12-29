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
  // QA-036 (UAT 29.12.2026: "Hesap Ayarlari", "Rol Grup Menu"): the remaining words of the registry file names.
  Ayarlari: 'Ayarları', Menu: 'Menü', Kullanici: 'Kullanıcı', Tanimli: 'Tanımlı', Ozel: 'Özel', Gozden: 'Gözden', Gecirme: 'Geçirme', Yonetisim: 'Yönetişim',
  Yonetisimi: 'Yönetişimi', Cevresel: 'Çevresel', Zekasi: 'Zekâsı', Yazilim: 'Yazılım', Surum: 'Sürüm', Kabulu: 'Kabulü', Uretim: 'Üretim', Isletimi: 'İşletimi',
  Dagitim: 'Dağıtım', Donus: 'Dönüş', Cevrimdisi: 'Çevrimdışı', Esitleme: 'Eşitleme', Planli: 'Planlı', Detayli: 'Detaylı', Operasyonlari: 'Operasyonları',
  Uctan: 'Uçtan', Yasam: 'Yaşam', Dongusu: 'Döngüsü', Sorvey: 'Sörvey', Yakin: 'Yakın', Hazirligi: 'Hazırlığı', Alanlari: 'Alanları', Odul: 'Ödül',
  Tesvik: 'Teşvik', Yapilandirilabilir: 'Yapılandırılabilir', Is: 'İş', Akisi: 'Akışı', Ekrani: 'Ekranı', Varlik: 'Varlık', Adaptor: 'Adaptör', Islev: 'İşlev',
}
// QA-036: the same titles in English (any other language reads the English title; a word without an entry keeps its Turkish form).
const english: Record<string, string> = {
  Personel: 'Personnel', Organizasyon: 'Organization', Vardiya: 'Shift', ve: 'and', Murettebat: 'Crew', Yonetimi: 'Management', Yonetim: 'Management',
  Raporlama: 'Reporting', Kontrollu: 'Controlled', Dokuman: 'Document', Kanit: 'Evidence', Egitim: 'Training', Yetkinlik: 'Competence', Belge: 'Certificate',
  Bildirim: 'Notification', Donatim: 'Manning', Goreve: 'Fitness for', Uygunluk: 'Duty', Calisma: 'Work', Dinlenme: 'Rest', Ortak: 'Common', Islem: 'Transaction',
  Sozlesmeleri: 'Contracts', Filo: 'Fleet', Sirket: 'Company', Gemi: 'Ship', Ana: 'Master', Veri: 'Data', Emniyet: 'Safety', Aksiyonlari: 'Actions',
  Uygunsuzluk: 'Nonconformity', Refah: 'Welfare', Sikayet: 'Complaints', Sertifikasyon: 'Certification', Varlik: 'Asset', Ekipman: 'Equipment', Planli: 'Planned',
  Bakim: 'Maintenance', Detayli: 'Detailed', Operasyonlari: 'Operations', Koordinasyonu: 'Coordination', Romorkor: 'Tug', Uctan: 'End-to-end', Uca: '',
  Mevzuat: 'Regulatory', Kaynak: 'Source', Uygulanabilirlik: 'Applicability', Yasam: 'Life', Dongusu: 'Cycle', Sertifika: 'Certificate', Sorvey: 'Survey',
  Olay: 'Incident', Yakin: 'Near', Kaza: 'Miss', Gizli: 'Confidential', Ogrenme: 'Learning', Acil: 'Emergency', Durum: '', Hazirligi: 'Preparedness',
  Muster: 'Muster', Tatbikat: 'Drill', Komuta: 'Command', Alanlari: 'Areas', Odul: 'Reward', Takdir: 'Recognition', Tesvik: 'Incentive', Islev: 'Function',
  Parametreleri: 'Parameters', Politika: 'Policy', Sicili: 'Register', Yapilandirilabilir: 'Configurable', Is: 'Work', Akisi: 'Flow', Ekrani: 'Screen',
  Rol: 'Role', Grup: 'Group', Menu: 'Menu', Yetkileri: 'Permissions', Hesap: 'Account', Ayarlari: 'Settings', Yetkilendirme: 'Authorization',
  Kullanici: 'User', Tanimli: 'Defined', Ozel: 'Custom', Alan: 'Field', Denetim: 'Audit', Gozden: 'Review', Gecirme: '', Yonetisim: 'Governance',
  Yonetisimi: 'Governance', Cevresel: 'Environmental', Kayit: 'Record', Defter: 'Book', Zekasi: 'Intelligence', Sinyalleri: 'Signals', Teknik: 'Technical',
  Tedarik: 'Supply', Stok: 'Stock', Yazilim: 'Software', Surum: 'Release', Kabulu: 'Acceptance', Uretim: 'Production', Isletimi: 'Operation', Dagitim: 'Deployment',
  Geri: 'Roll', Donus: 'back', Siber: 'Cyber', Guvenlik: 'Security', Mahremiyet: 'Privacy', Entegrasyon: 'Integration', Adaptor: 'Adapter', Mobil: 'Mobile',
  Cevrimdisi: 'Offline', Cihaz: 'Device', Esitleme: 'Sync', Kayitlari: 'Records', Hazirlik: 'Readiness', Kalkis: 'Departure', Operasyon: 'Operations', Uyum: 'Compliance',
}
/** "52.01_POSEIDON_HR_Personel_..._Tam_Analiz_Rev6(1).docx" → "HR Personel ... Yönetimi". */
export function documentTitle(file: string | null | undefined, locale?: Locale): string | null {
  if (!file) return null
  const words = file.replace(/\.[a-z]+$/i, '').replace(/\(\d+\)/g, '').replace(/^\d+(?:\.\d+)*_/, '').replace(/^POSEIDON_/i, '')
    .replace(/_(Tam_Analiz|Birlesik_Analiz|Analizi?|TR|Rev\d+)(?=_|$).*$/i, '').split('_').filter(Boolean)
  const inEnglish = locale !== undefined && locale !== 'tr'
  const title = words.map(word => inEnglish && Object.hasOwn(english, word) ? english[word] : turkish[word] ?? word).filter(Boolean).join(' ').trim()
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
