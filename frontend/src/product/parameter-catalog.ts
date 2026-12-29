// UXF-03 (PO UAT 21.12.2026): "Parametreler ekranı çok kötü … içerisindeki detaylar hep İngilizce". Every one of the 354
// definitions of 54.01 Rev4 (contracts/parameters.v1.json) gets a plain business name and description in Turkish and English;
// the technical key is shown only as secondary text. Groups follow the module (analysis document) that owns the definition.
import type { Locale } from '../i18n'
import catalog from './parameter-catalog.json' with { type: 'json' }
import { parameterTitle } from './parameter-presentation'
import { codeText } from '../lib/code-label'
import type { InventoryItem, ParameterValue } from './parameter-api'

type Entry = [trName: string, trDesc: string, enName: string, enDesc: string]
const entries = catalog as unknown as Record<string, Entry>
const turkish = (lang: Locale) => lang === 'tr'

/** The business name of a parameter; an unknown key (a newer server) falls back to its spelled-out key, never a blank. */
export function parameterName(key: string, lang: Locale): string {
  const e = entries[key]
  return e ? (turkish(lang) ? e[0] : e[2]) : parameterTitle(key)
}
/** One or two plain sentences on what the parameter controls; empty when the catalogue does not know the key. */
export function parameterDescription(key: string, lang: Locale): string {
  const e = entries[key]
  return e ? (turkish(lang) ? e[1] : e[3]) : ''
}
export const catalogued = (key: string) => Object.hasOwn(entries, key)

// Owner document number → module group. Owner domains such as "54.01 Security" or "60.03+59.02" belong to the first document.
const groups: Record<string, [tr: string, en: string]> = {
  '17.01': ['Yapay zekâ yönetişimi ve veri', 'AI governance and data'],
  '52.01': ['Personel, organizasyon ve vardiya', 'People, organization and shifts'],
  '52.02': ['Hesap ayarları ve yetkilendirme', 'Account settings and authorization'],
  '53.01': ['Eğitim, yetkinlik ve STCW belgeleri', 'Training, competence and STCW documents'],
  '54.01': ['Parametreler ve politika sicili', 'Parameters and policy register'],
  '54.02': ['Roller, menüler ve işlem yetkileri', 'Roles, menus and action permissions'],
  '54.03': ['İş akışı ve onaylar', 'Workflow and approvals'],
  '54.04': ['Özel alanlar', 'Custom fields'],
  '55.01': ['Raporlama ve gösterge panoları', 'Reporting and dashboards'],
  '57.01': ['Ödül, takdir ve teşvik', 'Rewards, recognition and incentives'],
  '58.01': ['Kurulum ve bildirimler', 'Onboarding and notifications'],
  '58.02': ['Kontrollü doküman ve kanıt', 'Controlled documents and evidence'],
  '58.03': ['Ortak işlem kuralları', 'Common transaction rules'],
  '58.04': ['Donatım, göreve uygunluk ve dinlenme', 'Manning, fitness for duty and rest'],
  '59.01': ['Filo, şirket ve gemi ana verileri', 'Fleet, company and vessel master data'],
  '59.02': ['SMS aksiyonları, uygunsuzluk ve DÖF', 'SMS actions, nonconformities and CAPA'],
  '59.03': ['MLC, refah ve şikâyetler', 'MLC, welfare and complaints'],
  '59.04': ['Ekipman ve planlı bakım', 'Equipment and planned maintenance'],
  '60.01': ['Gemi operasyonları ve emniyet koordinasyonu', 'Ship operations and safety coordination'],
  '60.02': ['Römorkör operasyonları', 'Tug operations'],
  '60.03': ['Mevzuat kaynakları ve uygulanabilirlik', 'Regulatory sources and applicability'],
  '60.04': ['Gemi sertifikaları ve sörveyler', 'Ship certificates and surveys'],
  '61.01': ['Olay, ramak kala ve gizli bildirim', 'Incidents, near misses and confidential reports'],
  '61.02': ['Acil durum hazırlığı ve tatbikatlar', 'Emergency preparedness and drills'],
  '61.03': ['Ortak komuta ve emniyet çalışma alanları', 'Joint command and safety workspaces'],
  '62.02': ['MARPOL, balast suyu ve çevre kayıtları', 'MARPOL, ballast water and environmental records'],
  '62.04': ['Denetim, PSC ve vetting', 'Audits, PSC and vetting'],
  '63.01': ['Teknik tedarik ve stok', 'Technical procurement and stock'],
  '63.02': ['Entegrasyonlar', 'Integrations'],
  '63.03': ['Mobil ve çevrimdışı kullanım', 'Mobile and offline use'],
  '63.04': ['Yönetim gözden geçirmesi', 'Management review'],
  '63.06': ['Siber güvenlik ve mahremiyet', 'Cyber security and privacy'],
  '64.01': ['Emniyet zekâsı ve filo sinyalleri', 'Safety intelligence and fleet signals'],
  '65.01': ['Üretim işletimi ve dağıtım', 'Production operation and deployment'],
  '65.02': ['Sürüm kabulü, pilot ve UAT', 'Release acceptance, pilot and UAT'],
  security: ['Güvenlik ve gizlilik', 'Security and privacy'],
}
/** The group of a definition: the owning document number, or "security" for the two rows the source assigns to a function. */
export function groupOf(item: Pick<InventoryItem, 'ownerDomain'>): string {
  const number = /^\d\d\.\d\d/.exec(item.ownerDomain)?.[0]
  return number ?? 'security'
}
export function groupLabel(group: string, lang: Locale): string {
  const g = groups[group]
  return g ? (turkish(lang) ? g[0] : g[1]) : group
}
/** Groups present in the inventory, ordered by their label in the reader's language, with their sizes. */
export function groupOptions(items: readonly Pick<InventoryItem, 'ownerDomain'>[], lang: Locale): { id: string; label: string; count: number }[] {
  const counts = new Map<string, number>()
  for (const item of items) counts.set(groupOf(item), (counts.get(groupOf(item)) ?? 0) + 1)
  return [...counts].map(([id, count]) => ({ id, label: groupLabel(id, lang), count })).sort((a, b) => a.label.localeCompare(b.label, lang))
}

const units: Record<string, [tr: string, en: string]> = {
  COUNT: ['adet', 'items'], SECOND: ['saniye', 'seconds'], MINUTE: ['dakika', 'minutes'], HOUR: ['saat', 'hours'], DAY: ['gün', 'days'],
  MiB: ['MiB', 'MiB'], BYTE: ['bayt', 'bytes'], MILLISECOND: ['milisaniye', 'milliseconds'], NON_MONETARY_POINTS: ['puan', 'points'],
  // QA-035 (UAT 29.12.2026: raw "HOUR", "CEL"): the UCUM / UN-ECE unit codes the registry also uses.
  CEL: ['°C', '°C'], KEL: ['K', 'K'], PERCENT: ['%', '%'], HUR: ['saat', 'hours'], MIN: ['dakika', 'minutes'], SEC: ['saniye', 'seconds'],
}
export function unitLabel(unit: string | null, lang: Locale): string {
  if (!unit) return ''
  const u = units[unit]
  if (u) return turkish(lang) ? u[0] : u[1]
  // Any other unit code through the shared code dictionary (17 languages); an unknown one is shown as written.
  const known = codeText(unit, lang)
  return known.known ? known.label : unit
}

/**
 * A value as a person reads it: "60 dakika", "Açık"/"Kapalı", a list as comma-separated text. `raw` is the canonical JSON the
 * server sends for a source default ("60", "false", "[\"A\"]"); a value that is not JSON is shown as it is.
 */
export function formatValue(value: ParameterValue | undefined, unit: string | null, lang: Locale, words: { on: string; off: string }): string {
  if (value === null || value === undefined) return ''
  if (typeof value === 'boolean') return value ? words.on : words.off
  if (typeof value === 'number') return `${value.toLocaleString(lang)}${unit ? ' ' + unitLabel(unit, lang) : ''}`
  if (typeof value === 'string') return value
  if (Array.isArray(value)) return value.map(v => formatValue(v, null, lang, words)).join(', ')
  return Object.entries(value).map(([k, v]) => `${k}: ${formatValue(v, null, lang, words)}`).join(' · ')
}
export function parseDefault(raw: string | null): ParameterValue | undefined {
  if (raw === null) return undefined
  try { return JSON.parse(raw) as ParameterValue } catch { return raw }
}
export const formatDefault = (raw: string | null, unit: string | null, lang: Locale, words: { on: string; off: string }) =>
  formatValue(parseDefault(raw), unit, lang, words)
/** Whether the typed form can carry the default directly (whole numbers and switches); a policy reference is chosen by a person. */
export const defaultApplicable = (item: Pick<InventoryItem, 'valueType' | 'sourceDefault'>) =>
  item.sourceDefault !== null && (item.valueType === 'INTEGER' || item.valueType === 'BOOLEAN')
