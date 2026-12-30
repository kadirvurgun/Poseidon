import { isGuid } from './identifiers'

// PO-UAT U-01 (05.12.2026): the 45 v6 coverage-matrix route IDs without a page of their own.
// Each one either opens the existing page that delivers its function (FULL) or the page that delivers part of it
// (PARTIAL, gap written below and in .runtime/po-uat-20261205/missing-screens.md), or it is listed as missing.
// A PARTIAL alias is not a claim of functional equivalence; it only stops the address from failing with an access error.
type Alias = (rest: string[], params: URLSearchParams) => string
export type AliasCoverage = 'FULL' | 'PARTIAL'

const vesselOf = (rest: string[], params: URLSearchParams) => {
  const value = rest[0] ?? params.get('vessel') ?? ''
  return isGuid(value) ? value.toLowerCase() : null
}
const recordOf = (rest: string[], params: URLSearchParams, name: string) => {
  const value = rest[1] ?? params.get(name) ?? ''
  return isGuid(value) ? value.toLowerCase() : null
}
/** A screen whose page reads `?vessel=`. */
const queryVessel = (target: string, extra: (rest: string[], params: URLSearchParams) => Record<string, string> = () => ({})): Alias => (rest, params) => {
  const vessel = vesselOf(rest, params), query = new URLSearchParams()
  if (vessel) { query.set('vessel', vessel); for (const [k, v] of Object.entries(extra(rest, params))) query.set(k, v) }
  return `${target}${query.size ? `?${query}` : ''}`
}
/** A register tab of the safety-event list; the tab is kept even before a vessel is chosen. */
const register = (group: string): Alias => (rest, params) => {
  const vessel = vesselOf(rest, params), query = new URLSearchParams()
  if (vessel) query.set('vessel', vessel)
  query.set('group', group)
  return `/app/safety-events?${query}`
}
const withEvent = (rest: string[], params: URLSearchParams): Record<string, string> => { const id = recordOf(rest, params, 'event'); return id ? { event: id } : {} }
/** A screen whose page reads `/<vessel>`. */
const pathVessel = (target: string): Alias => (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `${target}/${vessel}` : target }
const fixedPage = (target: string): Alias => () => target

export const aliasRoutes: Record<string, Alias> = {
  // Olay ve ramak kala → Olaylar ve ramak kala (safety-events-api.ts categories NEAR_MISS, INCIDENT, ACCIDENT, OBSERVATION).
  // IDEAS-RISK (05.12.2026): the register tabs filter on the server by a closed category group.
  'near-miss-register': register('NEAR_MISS'),
  'incident-register': register('INCIDENT'),
  'near-miss-detail': queryVessel('/app/safety-events', withEvent),
  'incident-investigation': queryVessel('/app/safety-events', withEvent),
  'safety-observation': queryVessel('/app/safety-events', () => ({ new: '1' })),
  // Emniyetsiz davranış/durum: a new report with the UNSAFE_ACT preset on the same blame-free channel; without a vessel the UNSAFE tab.
  'unsafe-act': (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `/app/safety-events?vessel=${vessel}&new=1&category=UNSAFE_ACT` : '/app/safety-events?group=UNSAFE' },
  // Yapılandırma.
  'parameter-registry': fixedPage('/app/tenant-configuration'),
  'workflow-designer': fixedPage('/app/workflow-engine'),
  'workflow-versions': fixedPage('/app/workflow-engine'),
  'audit-log': (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `/app/audit?vesselId=${vessel}` : '/app/audit' },
  // İK → Personel ve organizasyon, atama, yetkinlik ve vardiya ekranları.
  'personnel-register': fixedPage('/app/people-workspace'),
  // Employment history = the person card (every employment with its period and state) and the employment card (placements,
  // contracts, transfers, exit plans and the state history). With a person the card of that person opens.
  'employment-history': (rest, params) => { const value = rest[0] ?? params.get('person') ?? ''; return isGuid(value) ? `/app/people-workspace/${value.toLowerCase()}` : '/app/people-workspace' },
  'onboard-offboard': (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `/app/crew-assignments?vesselId=${vessel}` : '/app/crew-assignments' },
  'watch-rest-register': pathVessel('/app/watchkeeping'),
  // Öneri → Takdir önerileri: an accepted idea opens the nomination form there with the idea as its evidence reference.
  'idea-recognition': (_rest, params) => { const idea = params.get('idea'); return idea && /^IDEA-[0-9A-F]{8}$/.test(idea) ? `/app/recognition-review?idea=${idea}` : '/app/recognition-review' },
}

/** Coverage of every alias above; the PARTIAL gap is described in missing-screens.md and route-coverage-20261205.md. */
export const aliasCoverage: Record<string, AliasCoverage> = {
  'near-miss-register': 'FULL', 'incident-register': 'FULL', 'near-miss-detail': 'FULL', 'incident-investigation': 'FULL',
  'safety-observation': 'FULL', 'unsafe-act': 'FULL',
  'parameter-registry': 'FULL', 'workflow-designer': 'FULL', 'workflow-versions': 'FULL',
  'audit-log': 'FULL', 'personnel-register': 'FULL',
  'employment-history': 'FULL', 'onboard-offboard': 'FULL',
  'watch-rest-register': 'FULL', 'idea-recognition': 'FULL',
}

/** Route IDs with no page that delivers their function: "Sayfa bulunamadı" until their screens are built. */
export const missingRoutes: Record<string, string> = {
}

/** Wave 10 (05-06.12.2026): v6 IDs that were missing or partial and now open a page of their own (route-registry.ts). */
export const builtRoutes: Record<string, string> = {
  'ptw-center': 'PTW', 'ptw-application': 'PTW', 'ptw-hazard-controls': 'PTW', 'ptw-isolation': 'PTW', 'ptw-gas-check': 'PTW', 'ptw-approval': 'PTW', 'ptw-closeout': 'PTW',
  'idea-inbox': 'Öneri', 'idea-new': 'Öneri', 'idea-evaluation': 'Öneri', 'idea-benefit': 'Öneri', 'idea-history': 'Öneri',
  'risk-periodic-review': 'Risk', 'risk-register': 'Risk', 'risk-control-matrix': 'Risk', 'action-plan': 'Olay ve ramak kala',
  'dynamic-fields': 'Yapılandırma', 'system-lookups': 'Yapılandırma', 'report-builder': 'Yapılandırma', 'saved-reports': 'Yapılandırma',
  'scheduled-reports': 'Yapılandırma', 'system-branding': 'Yapılandırma', 'permission-matrix': 'Yapılandırma', 'user-groups': 'Yapılandırma', 'users-mfa': 'Yapılandırma',
  // HR-PARTIAL-SCREENS-20261207: the four HR IDs that only opened a page delivering part of their function.
  'position-definitions': 'İK', 'training-plan': 'İK', 'crew-qualification-review': 'İK', 'crew-hr-dashboard': 'İK',
  // REWARD-INCENTIVE-20261207: the last PARTIAL alias; 57.01 Rev3 rubrics, catalog, reviews, points ledger, awards and appeals.
  'reward-and-incentive': 'Takdir',
}

/**
 * Menu filter synonyms: the analysis names of the aliased IDs find the page that delivers them (U-01 "menüde bulunabilir").
 * Search terms only; never shown as labels and never a grant (the item itself must already be in the authorized menu).
 */
export const menuSynonyms: Readonly<Record<string, readonly string[]>> = Object.freeze({
  'safety-events': ['Ramak kala kaydı', 'Olay kaydı', 'Olay soruşturması', 'Emniyet gözlemi', 'Emniyetsiz davranış', 'Emniyetsiz durum', 'Near miss register', 'Incident register', 'Incident investigation', 'Safety observation', 'Unsafe act', 'Unsafe condition'],
  'api-keys': ['API anahtarı', 'API key', 'Erişim anahtarı', 'Access key', 'Bearer'],
  'ais-map': ['AIS', 'MMSI', 'Gemi konumu', 'Vessel position', 'Harita', 'Map'],
  'remote-operations': ['ROC', 'MASS', 'Uzaktan operasyon merkezi', 'Remote operation centre', 'Otonom gemi', 'Autonomous ship', 'Müdahale kuyruğu', 'Intervention queue'],
  vdr: ['VDR', 'S-VDR', 'Seyir veri kaydedicisi', 'Kara kutu', 'Voyage data recorder', 'Black box'],
  'ptw-center': ['İş izni', 'Permit to work', 'İzin başvurusu', 'Permit application', 'Tehlikeler ve kontroller', 'Hazards and controls', 'İzolasyon', 'LOTO', 'Isolation', 'Gaz ölçümü', 'Gas test', 'İzin onayı', 'Permit approval', 'Askı ve kapanış', 'Close-out', 'Sıcak iş', 'Hot work', 'Kapalı alan', 'Enclosed space'],
  'safety-register': ['Emniyet kayıtları', 'Tüm emniyet kayıtları', 'Safety records', 'Safety register'],
  'action-plan': ['Aksiyon planı', 'DÖF', 'Düzeltici önleyici faaliyet', 'Action plan', 'CAPA'],
  'idea-inbox': ['Öneri sistemi', 'Çalışan önerisi', 'İyileştirme önerisi', 'Suggestion', 'Improvement idea'],
  'tenant-configuration': ['Parametre sicili', 'Parameter registry'],
  'workflow-engine': ['İş akışı tasarımcısı', 'İş akışı sürümleri', 'Workflow designer', 'Workflow versions'],
  'system-lookups': ['Dinamik alanlar', 'Ek alanlar', 'Seçim listeleri', 'Sistem tanımları', 'Dynamic fields', 'Lookups'],
  'report-builder': ['Kayıtlı raporlar', 'Zamanlanmış raporlar', 'Hazır raporlar', 'Saved reports', 'Scheduled reports'],
  'permission-matrix': ['Kullanıcı grupları', 'Kullanıcılar ve MFA', 'User groups', 'Users and MFA'],
  'system-branding': ['Logo', 'Tema varsayılanı', 'Branding'],
  audit: ['Denetim kaydı', 'Audit log'],
  'people-workspace': ['Personel sicili', 'İstihdam geçmişi', 'Personnel register', 'Employment history'],
  'crew-assignments': ['Gemiye katılış ve ayrılış', 'Onboard and offboard'],
  'crew-qualification-review': ['Mürettebat yeterlilik incelemesi', 'Crew qualification review'],
  watchkeeping: ['Vardiya ve dinlenme kaydı', 'Watch and rest register'],
  'recognition-review': ['Öneri takdiri', 'Idea recognition'],
  'crew-hr-dashboard': ['Mürettebat İK panosu', 'Crew HR dashboard'],
})
