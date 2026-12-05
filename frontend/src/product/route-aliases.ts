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
const withEvent = (rest: string[], params: URLSearchParams): Record<string, string> => { const id = recordOf(rest, params, 'event'); return id ? { event: id } : {} }
/** A screen whose page reads `/<vessel>`. */
const pathVessel = (target: string): Alias => (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `${target}/${vessel}` : target }
const fixedPage = (target: string): Alias => () => target

export const aliasRoutes: Record<string, Alias> = {
  // Olay ve ramak kala → Olaylar ve ramak kala (safety-events-api.ts categories NEAR_MISS, INCIDENT, ACCIDENT, OBSERVATION).
  'near-miss-register': queryVessel('/app/safety-events'),
  'incident-register': queryVessel('/app/safety-events'),
  'near-miss-detail': queryVessel('/app/safety-events', withEvent),
  'incident-investigation': queryVessel('/app/safety-events', withEvent),
  'safety-observation': queryVessel('/app/safety-events', () => ({ new: '1' })),
  'action-plan': queryVessel('/app/safety-events', withEvent),
  // Risk → Risk değerlendirmesi (per-vessel assessments; controls per hazard with initial/residual rating).
  'risk-register': pathVessel('/app/risk-assessment'),
  'risk-control-matrix': pathVessel('/app/risk-assessment'),
  // Yapılandırma.
  'parameter-registry': fixedPage('/app/tenant-configuration'),
  'workflow-designer': fixedPage('/app/workflow-engine'),
  'workflow-versions': fixedPage('/app/workflow-engine'),
  'audit-log': (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `/app/audit?vesselId=${vessel}` : '/app/audit' },
  // İK → Personel ve organizasyon, atama, yetkinlik ve vardiya ekranları.
  'personnel-register': fixedPage('/app/people-workspace'),
  'position-definitions': fixedPage('/app/people-workspace/positions'),
  'employment-history': fixedPage('/app/people-workspace'),
  'onboard-offboard': (rest, params) => { const vessel = vesselOf(rest, params); return vessel ? `/app/crew-assignments?vesselId=${vessel}` : '/app/crew-assignments' },
  'training-plan': pathVessel('/app/training-position-matrix'),
  'crew-qualification-review': pathVessel('/app/crew-eligibility'),
  'watch-rest-register': pathVessel('/app/watchkeeping'),
  'reward-and-incentive': fixedPage('/app/recognition-review'),
  'crew-hr-dashboard': fixedPage('/app/crew-dashboard'),
  // Öneri → Takdir önerileri (IMPROVEMENT contributions are nominated and decided there).
  'idea-recognition': fixedPage('/app/recognition-review'),
}

/** Coverage of every alias above; the PARTIAL gap is described in missing-screens.md and route-coverage-20261205.md. */
export const aliasCoverage: Record<string, AliasCoverage> = {
  'near-miss-register': 'PARTIAL', 'incident-register': 'PARTIAL', 'near-miss-detail': 'FULL', 'incident-investigation': 'FULL',
  'safety-observation': 'FULL', 'action-plan': 'PARTIAL', 'risk-register': 'PARTIAL', 'risk-control-matrix': 'PARTIAL',
  'parameter-registry': 'FULL', 'workflow-designer': 'FULL', 'workflow-versions': 'FULL',
  'audit-log': 'FULL', 'personnel-register': 'FULL', 'position-definitions': 'PARTIAL',
  'employment-history': 'PARTIAL', 'onboard-offboard': 'FULL', 'training-plan': 'PARTIAL', 'crew-qualification-review': 'PARTIAL',
  'watch-rest-register': 'FULL', 'reward-and-incentive': 'PARTIAL', 'crew-hr-dashboard': 'PARTIAL', 'idea-recognition': 'PARTIAL',
}

/** Route IDs with no page that delivers their function: "Sayfa bulunamadı" until their screens are built. */
export const missingRoutes: Record<string, string> = {
  'ptw-center': 'PTW', 'ptw-application': 'PTW', 'ptw-hazard-controls': 'PTW', 'ptw-isolation': 'PTW', 'ptw-gas-check': 'PTW', 'ptw-approval': 'PTW', 'ptw-closeout': 'PTW',
  'idea-inbox': 'Öneri', 'idea-new': 'Öneri', 'idea-evaluation': 'Öneri', 'idea-benefit': 'Öneri', 'idea-history': 'Öneri',
  'unsafe-act': 'Olay ve ramak kala', 'risk-periodic-review': 'Risk',
}

/** Wave 10 (05.12.2026): v6 IDs that were missing or partial and now open a page of their own (route-registry.ts). */
export const builtRoutes: Record<string, string> = {
  'dynamic-fields': 'Yapılandırma', 'system-lookups': 'Yapılandırma', 'report-builder': 'Yapılandırma', 'saved-reports': 'Yapılandırma',
  'scheduled-reports': 'Yapılandırma', 'system-branding': 'Yapılandırma', 'permission-matrix': 'Yapılandırma', 'user-groups': 'Yapılandırma', 'users-mfa': 'Yapılandırma',
}

/**
 * Menu filter synonyms: the analysis names of the aliased IDs find the page that delivers them (U-01 "menüde bulunabilir").
 * Search terms only; never shown as labels and never a grant (the item itself must already be in the authorized menu).
 */
export const menuSynonyms: Readonly<Record<string, readonly string[]>> = Object.freeze({
  'safety-events': ['Ramak kala kaydı', 'Olay kaydı', 'Olay soruşturması', 'Emniyet gözlemi', 'Aksiyon planı', 'Near miss register', 'Incident register', 'Incident investigation', 'Safety observation', 'Action plan'],
  'risk-assessment': ['Risk sicili', 'Risk kontrol matrisi', 'Risk register', 'Risk control matrix'],
  'tenant-configuration': ['Parametre sicili', 'Parameter registry'],
  'workflow-engine': ['İş akışı tasarımcısı', 'İş akışı sürümleri', 'Workflow designer', 'Workflow versions'],
  'system-lookups': ['Dinamik alanlar', 'Ek alanlar', 'Seçim listeleri', 'Sistem tanımları', 'Dynamic fields', 'Lookups'],
  'report-builder': ['Kayıtlı raporlar', 'Zamanlanmış raporlar', 'Hazır raporlar', 'Saved reports', 'Scheduled reports'],
  'permission-matrix': ['Kullanıcı grupları', 'Kullanıcılar ve MFA', 'User groups', 'Users and MFA'],
  'system-branding': ['Logo', 'Tema varsayılanı', 'Branding'],
  audit: ['Denetim kaydı', 'Audit log'],
  'people-workspace': ['Personel sicili', 'Pozisyon tanımları', 'İstihdam geçmişi', 'Personnel register', 'Position definitions', 'Employment history'],
  'crew-assignments': ['Gemiye katılış ve ayrılış', 'Onboard and offboard'],
  'training-position-matrix': ['Eğitim planı', 'Training plan'],
  'crew-eligibility': ['Mürettebat yeterlilik incelemesi', 'Crew qualification review'],
  watchkeeping: ['Vardiya ve dinlenme kaydı', 'Watch and rest register'],
  'recognition-review': ['Ödül ve teşvik', 'Öneri takdiri', 'Reward and incentive', 'Idea recognition'],
  'crew-dashboard': ['Mürettebat İK panosu', 'Crew HR dashboard'],
})
