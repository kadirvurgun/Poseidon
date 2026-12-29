// UAT2 menu v2 (PO 07.12.2026, .runtime/po-uat-20261207/menu-tree.txt): 10 sections, 14 groups and 59 pages instead of 199
// menu items. Presentation only: the server still projects which destinations a caller may open (/api/v1/workspace), a page
// is shown only with an authorized view, and hiding a page never grants or removes anything.
//
// Every old route key keeps its own /app/<key> address and its own workspace. In the new menu it is a VIEW of one page:
//   page   – a landing view of the page ("Sayfa" in the Eşleme sheet),
//   tab    – a tab of the page (the tab host renders the existing workspace of that route),
//   filter – a list filter of the page (ISM, SOLAS, MLC ... libraries; certificate families),
//   action – a button of the page (new request, renew, compare, report designer),
//   role   – a role view of Bugün (the former role dashboards),
//   topbar – opened from the top bar on every screen (Copilot),
//   mobile – only on the mobile app home screen; not in the desktop menu.
// The 199 `sheetRows` are the Eşleme sheet row by row (key, new page, placement, former Turkish menu name). The `extraRows`
// are destinations added after the PO's export (ideas, risk register, reward, HR pages, vessel-only lens items); the tests
// prove every sheet key is placed exactly once and every server destination key has a place.
//
// DESIGN-04 (PO 15.12.2026, "sol menü hâlâ çok karışık"): the sidebar lists PAGES only, plus a few views of the open page. Views
// that belong together (viewGroups below) take one sidebar row at most; their siblings are chosen inside the page: the dashboards
// of Bugün as one tab row, the others as toggle chips. Tanımlamalar and Altyapı are one section, Ayarlar.

export type MenuSectionKey = 'today' | 'fleet' | 'operations' | 'tug' | 'safety' | 'technical' | 'people' | 'compliance' | 'analysis' | 'settings'
/** Vehicle type a page needs ("Görünürlük"): shown for that kind or while no vehicle is selected; hidden for the other kind. */
export type MenuVessel = 'ship' | 'cargo' | 'tug'
/** Audience of the "Görünürlük" column. Documentation only: the server projection decides who sees a page, never this field. */
export type MenuAudience = 'everyone' | 'office' | 'technical' | 'technical-office' | 'people-office' | 'compliance' | 'management' | 'admin' | 'admin-compliance' | 'project'
export type MenuPlacement = 'page' | 'tab' | 'filter' | 'action' | 'role' | 'topbar' | 'mobile'
export type MenuView = Readonly<{ key: string; page: string; placement: MenuPlacement; formerName: string | null; source: 'sheet' | 'extra' }>
export type MenuPage = Readonly<{ id: string; section: MenuSectionKey; group: string | null; label: string; vessel: MenuVessel | null; audience: MenuAudience; views: readonly MenuView[] }>
export type MenuGroup = Readonly<{ key: string; section: MenuSectionKey; label: string }>
export type MenuSection = Readonly<{ key: MenuSectionKey; label: string; pages: readonly MenuPage[] }>

const sectionRows: [MenuSectionKey, string][] = [
  ['today', 'pairs.m_a2e0000000000001'], // Bugün
  ['fleet', 'pairs.m_a2e0000000000002'], // Filo
  ['operations', 'pairs.m_a2e0000000000003'], // Operasyon
  ['tug', 'pairs.m_a2e0000000000004'], // Römorkör
  ['safety', 'pairs.m_a2e0000000000005'], // Emniyet
  ['technical', 'pairs.m_a2e0000000000006'], // Teknik
  ['people', 'pairs.m_a2e0000000000007'], // Personel
  ['compliance', 'pairs.m_a2e0000000000008'], // Uyum
  ['analysis', 'pairs.m_a2e0000000000009'], // Raporlar (RPT-01: former Analiz; the four areas of docs/analysis/product-ux-gap-20261211.md §2.1)
  // DESIGN-04: one section again: the customer's own master data (Tanımlar), organization and system settings.
  ['settings', 'pairs.m_a2e000000000000a'], // Ayarlar
]
const groupRows: [string, MenuSectionKey, string][] = [
  ['voyage', 'operations', 'pairs.m_d4e0000000000001'], // Sefer ve yük (a group holds at least two pages)
  ['records', 'operations', 'pairs.m_a2e0001000000002'], // Kayıtlar
  ['permits-risk', 'safety', 'pairs.m_a2e0001000000004'], // İş izni ve risk
  ['culture', 'safety', 'pairs.m_a2e0001000000005'], // Kültür ve hazırlık
  ['maintenance', 'technical', 'pairs.m_a2e0001000000006'], // Bakım
  ['equipment', 'technical', 'pairs.m_a2e0001000000007'], // Ekipman
  ['supply', 'technical', 'pairs.m_a2e0001000000008'], // Tedarik
  ['certs-surveys', 'compliance', 'pairs.m_a2e0001000000009'], // Sertifika ve sörvey
  ['regulation', 'compliance', 'pairs.m_a2e000100000000a'], // Mevzuat
  ['audit', 'compliance', 'pairs.m_a2e000100000000b'], // Denetim
  ['definitions', 'settings', 'pairs.m_d3f1000000000002'], // Tanımlar
  ['organization', 'settings', 'pairs.m_a2e000100000000c'], // Organizasyon
  ['system', 'settings', 'pairs.m_a2e000100000000d'], // Sistem
]
const pageRows: [id: string, section: MenuSectionKey, group: string | null, label: string, vessel: MenuVessel | null, audience: MenuAudience][] = [
  ['today', 'today', null, 'pairs.m_a2e0002000000001', null, 'everyone'], // Bugün
  ['inbox', 'today', null, 'pairs.m_a2e0002000000002', null, 'everyone'], // Gelen kutum
  ['sync-conflicts', 'today', null, 'pairs.m_a2e0002000000003', null, 'everyone'], // Senkron çakışmaları
  ['fleet-overview', 'fleet', null, 'pairs.m_a2e0002000000004', null, 'office'], // Filo genel bakış
  ['vessel-workspace', 'fleet', null, 'pairs.m_a2e0002000000005', null, 'everyone'], // Gemi çalışma alanı
  ['voyage-center', 'operations', 'voyage', 'pairs.m_a2e0002000000006', 'ship', 'everyone'], // Sefer merkezi
  ['arrival-departure', 'operations', 'voyage', 'pairs.m_a2e0002000000007', 'ship', 'everyone'], // Varış, kalkış ve liman
  ['cargo-readiness', 'operations', 'voyage', 'pairs.m_a2e000200000000c', 'cargo', 'everyone'], // Yük hazırlığı
  ['ship-logs', 'operations', 'records', 'pairs.m_a2e0002000000008', 'ship', 'everyone'], // Gemi günlükleri
  ['noon', 'operations', 'records', 'pairs.m_a2e0002000000009', 'ship', 'everyone'], // Öğle raporu
  ['fuel-rob', 'operations', 'records', 'pairs.m_a2e000200000000a', 'ship', 'everyone'], // Yakıt ve ROB
  ['environment-downtime', 'operations', 'records', 'pairs.m_a2e000200000000b', 'ship', 'everyone'], // Çevre ve duruşlar
  // NP-05: a tug opens it too, to see why it is not rated.
  ['energy-emissions', 'operations', 'records', 'pairs.m_e505000000000001', null, 'everyone'], // Enerji ve emisyon
  ['tug-center', 'tug', null, 'pairs.m_a2e000200000000d', 'tug', 'everyone'], // Römorkör merkezi
  ['tug-jobs', 'tug', null, 'pairs.m_a2e000200000000e', 'tug', 'everyone'], // İşler
  ['tug-prep', 'tug', null, 'pairs.m_a2e000200000000f', 'tug', 'everyone'], // Hazırlık
  ['towage', 'tug', null, 'pairs.m_a2e0002000000010', 'tug', 'everyone'], // Römorkaj operasyonu
  ['tug-log', 'tug', null, 'pairs.m_a2e0002000000011', 'tug', 'everyone'], // Günlük ve geçmiş
  ['safety-overview', 'safety', null, 'pairs.m_a2e0002000000012', null, 'everyone'], // Emniyet genel bakış
  ['safety-reports', 'safety', null, 'pairs.m_a2e0002000000013', null, 'everyone'], // Olaylar ve bildirimler
  ['permits', 'safety', 'permits-risk', 'pairs.m_a2e0002000000014', null, 'everyone'], // İş izinleri
  ['risk', 'safety', 'permits-risk', 'pairs.m_a2e0002000000015', null, 'everyone'], // Risk değerlendirmesi
  ['moc', 'safety', 'permits-risk', 'pairs.m_a2e0002000000016', null, 'everyone'], // Değişiklik yönetimi
  ['barriers-culture', 'safety', 'culture', 'pairs.m_a2e0002000000017', null, 'everyone'], // Bariyerler ve kültür
  ['emergency', 'safety', 'culture', 'pairs.m_a2e0002000000018', null, 'everyone'], // Acil durum hazırlığı
  ['technical-overview', 'technical', null, 'pairs.m_a2e0002000000019', null, 'technical'], // Teknik genel bakış
  ['maintenance-jobs', 'technical', 'maintenance', 'pairs.m_a2e000200000001a', null, 'technical'], // Bakım işleri
  ['defect-actions', 'technical', 'maintenance', 'pairs.m_a2e000200000001b', null, 'technical'], // Arızalar ve önlemler
  ['service-reports', 'technical', 'maintenance', 'pairs.m_a2e000200000001c', null, 'technical'], // Servis raporları
  ['drydock', 'technical', 'maintenance', 'pairs.m_a2e000200000001d', null, 'technical'], // Havuzlama
  ['equipment-meters', 'technical', 'equipment', 'pairs.m_a2e000200000001e', null, 'technical'], // Ekipman ve sayaçlar
  ['reliability', 'technical', 'equipment', 'pairs.m_a2e000200000001f', null, 'technical'], // Güvenilirlik
  ['spares-stock', 'technical', 'supply', 'pairs.m_a2e0002000000020', null, 'technical'], // Yedek parça ve stok
  ['purchasing', 'technical', 'supply', 'pairs.m_a2e0002000000021', null, 'technical-office'], // Satın alma
  ['finance', 'technical', 'supply', 'pairs.m_a130000000000005', null, 'technical-office'], // Finans (NP-13)
  ['crew-people', 'people', null, 'pairs.m_a2e0002000000022', null, 'people-office'], // Mürettebat
  ['competence', 'people', null, 'pairs.m_a2e0002000000023', null, 'people-office'], // Yetkinlik ve eğitim
  ['fitness', 'people', null, 'pairs.m_a2e0002000000024', null, 'everyone'], // Göreve uygunluk
  ['watch-rest', 'people', null, 'pairs.m_a2e0002000000025', null, 'everyone'], // Vardiya ve dinlenme
  ['welfare', 'people', null, 'pairs.m_a2e0002000000026', null, 'everyone'], // Refah ve MLC
  ['payroll-page', 'people', null, 'pairs.m_a140000000000005', null, 'people-office'], // Bordro (NP-14)
  // NP-06: the signed-in seafarer's own records.
  ['my-profile-page', 'people', null, 'pairs.m_06a0000000000001', null, 'everyone'], // Profilim
  ['certificates', 'compliance', 'certs-surveys', 'pairs.m_a2e0002000000027', null, 'everyone'], // Sertifikalar
  ['surveys-psc', 'compliance', 'certs-surveys', 'pairs.m_a2e0002000000028', null, 'everyone'], // Sörvey ve PSC
  ['statutory-records', 'compliance', 'certs-surveys', 'pairs.m_a2e0002000000029', 'ship', 'everyone'], // Kanuni kayıtlar
  ['regulatory-center', 'compliance', 'regulation', 'pairs.m_a2e000200000002a', null, 'compliance'], // Mevzuat merkezi
  ['requirements-controls', 'compliance', 'regulation', 'pairs.m_a2e000200000002b', null, 'compliance'], // Gereksinimler ve kontroller
  ['applicability-page', 'compliance', 'regulation', 'pairs.m_a2e000200000002c', null, 'compliance'], // Uygulanabilirlik
  ['audit-evidence', 'compliance', 'audit', 'pairs.m_a2e000200000002e', null, 'everyone'], // Denetim ve kanıt
  ['controlled-documents', 'compliance', 'audit', 'pairs.m_a2e000200000002f', null, 'everyone'], // Kontrollü dokümanlar
  ['cyber', 'compliance', 'audit', 'pairs.m_a2e0002000000030', null, 'everyone'], // Siber güvenlik
  ['management-review-page', 'compliance', 'audit', 'pairs.m_a2e0002000000031', null, 'management'], // Yönetim gözden geçirmesi
  ['fleet-safety-analysis', 'analysis', null, 'pairs.m_a2e0002000000032', null, 'office'], // Filo emniyet analizi
  ['reports', 'analysis', null, 'pairs.m_a2e0002000000033', null, 'everyone'], // Rapor kütüphanesi (standard reports and the dashboard catalog)
  ['metrics', 'analysis', null, 'pairs.m_a2e0002000000034', null, 'office'], // Gösterge kataloğu
  ['vessels-tugs', 'settings', 'definitions', 'pairs.m_d3f1000000000001', null, 'admin'], // Gemiler ve römorkörler
  // UX-03: master data opens as its own list page instead of a tab of a settings page.
  // MD-02: fleet groups and the tenant's vessel type catalog.
  ['fleet-groups-page', 'settings', 'definitions', 'pairs.m_d3f1000000000004', null, 'admin'], // Filo grupları
  ['vessel-types-page', 'settings', 'definitions', 'pairs.m_d3f1000000000005', null, 'admin'], // Gemi tipleri
  // MD-04: the tenant part catalog.
  ['part-catalog-page', 'settings', 'definitions', 'pairs.m_d3f100000000000a', null, 'admin'], // Parça kataloğu
  // MD-03: the tenant training type catalog.
  ['training-types-page', 'settings', 'definitions', 'pairs.m_d3f100000000000c', null, 'admin'], // Eğitim tipleri
  ['credential-types-page', 'settings', 'definitions', 'pairs.m_c7ed000000000001', null, 'admin'], // Belge türü kataloğu (STCW-02)
  // MD-03: the tenant equipment type catalog.
  ['equipment-types-page', 'settings', 'definitions', 'pairs.m_d3f10000000000e7', null, 'admin'], // Ekipman tipleri
  // MD-03: the company lists that other screens offer as a choice (versioned, approved by another person).
  ['ports-page', 'settings', 'definitions', 'pairs.m_d3f1000000000006', null, 'admin'], // Limanlar
  ['suppliers-page', 'settings', 'definitions', 'pairs.m_d3f1000000000007', null, 'admin'], // Tedarikçiler
  // NP-12: master data of purchasing and stock.
  ['stock-locations-page', 'settings', 'definitions', 'pairs.m_a120000000000003', null, 'technical-office'], // Stok yerleri
  ['emission-factors-page', 'settings', 'definitions', 'pairs.m_e505000000000002', null, 'compliance'], // Emisyon faktörleri
  ['purchase-approval-limits-page', 'settings', 'definitions', 'pairs.m_a120000000000007', null, 'technical-office'], // Sipariş onay limitleri
  // NP-13: finance settings (base currency, match tolerances, portal link lifetime), approved by another person.
  ['finance-settings-page', 'settings', 'definitions', 'pairs.m_a130000000000004', null, 'technical-office'], // Finans ayarları
  // NP-14: wage scales per rank and pay component, approved by another person.
  ['wage-scales-page', 'settings', 'definitions', 'pairs.m_a140000000000004', null, 'people-office'], // Ücret skalaları
  // NP-11: the company's appraisal templates.
  ['appraisal-templates-page', 'settings', 'definitions', 'pairs.m_11b0000000000002', null, 'people-office'], // Değerlendirme şablonları
  ['ptw-work-types-page', 'settings', 'definitions', 'pairs.m_d3f1000000000008', null, 'admin'], // İş izni iş türleri
  ['required-certificates-page', 'settings', 'definitions', 'pairs.m_d3f1000000000009', null, 'admin'], // Zorunlu sertifikalar
  ['companies-page', 'settings', 'definitions', 'pairs.m_3ff4996c5348b429', null, 'admin'], // Şirketler
  ['code-lists', 'settings', 'definitions', 'pairs.m_c0f1a2b3c4d5e601', null, 'admin'], // Kod listeleri ve ek alanlar
  // UXF-10: the company's notification escalation rules are a company definition (the notification page with its rule grid opens here).
  ['notification-escalation-page', 'settings', 'definitions', 'pairs.m_e5c1000000000001', null, 'admin'], // Bildirim yükseltme kuralları
  // SET-01: the first-time setup checklist opens the Organizasyon group.
  ['setup-checklist-page', 'settings', 'organization', 'pairs.m_d3f100000000000b', null, 'admin'], // İlk kurulum
  ['companies-users', 'settings', 'organization', 'pairs.m_7c3d9a1e5b2f4a68', null, 'admin'], // Kullanıcılar ve yetkiler (UX-03: Şirketler moved to Tanımlar)
  ['system-definitions', 'settings', 'system', 'pairs.m_54010c24e7a1b301', null, 'admin'], // Parametreler ve sistem tanımları
  ['integrations', 'settings', 'system', 'pairs.m_a2e0002000000037', null, 'admin'], // Entegrasyonlar
  ['workflow-notifications', 'settings', 'system', 'pairs.m_a2e0002000000038', null, 'admin'], // İş akışı ve bildirimler
  ['system-status', 'settings', 'system', 'pairs.m_a2e0002000000039', null, 'admin'], // Sistem durumu
  ['regulatory-admin', 'settings', 'system', 'pairs.m_a2e000200000003a', null, 'admin-compliance'], // Mevzuat yönetimi
  ['project-pilot', 'settings', 'system', 'pairs.m_a2e000200000003b', null, 'project'], // Proje ve pilot
]
// Eşleme sheet: [route key, new page, placement, former menu name (TR)], in sheet order.
const sheetRows: [key: string, page: string, placement: MenuPlacement, formerName: string][] = [
  ['today', 'today', 'page', "Bugün"],
  ['production-home', 'today', 'role', "Operasyonel komuta ana sayfası"],
  ['command-center', 'today', 'tab', "Komuta merkezi"],
  ['command-bridge', 'today', 'tab', "Komuta köprüsü"],
  ['decision-center', 'today', 'tab', "Karar merkezi"],
  ['safety-inbox', 'inbox', 'tab', "Emniyet gelen kutum"],
  ['mobile-task-center', 'inbox', 'page', "Mobil görevlerim"],
  ['mobile-operations', 'inbox', 'mobile', "Mobil operasyon"],
  ['offline-conflict-center', 'sync-conflicts', 'page', "Önemli çakışma merkezi"],
  ['my-safety-impact', 'inbox', 'tab', "Emniyet katkım"],
  ['recommendation-inbox', 'inbox', 'tab', "Öneri takibi"],
  ['poseidon-copilot', 'today', 'topbar', "POSEIDON Copilot"],
  ['fleet', 'fleet-overview', 'page', "Filo"],
  ['my-vessel', 'vessel-workspace', 'page', "Gemim"],
  ['vessel-dashboard', 'vessel-workspace', 'tab', "Gemi genel bakış"],
  ['vessel-type-hub', 'vessel-workspace', 'tab', "Gemi tipleri"],
  ['tanker-workspace', 'vessel-workspace', 'tab', "Tankerler"],
  ['oil-tanker-workspace', 'vessel-workspace', 'tab', "Petrol tankerleri"],
  ['chemical-tanker-workspace', 'vessel-workspace', 'tab', "Kimyasal tankerler"],
  ['gas-tanker-workspace', 'vessel-workspace', 'tab', "Gaz tankerleri"],
  ['bulk-workspace', 'vessel-workspace', 'tab', "Dökme yük gemileri"],
  ['container-workspace', 'vessel-workspace', 'tab', "Konteyner gemileri"],
  ['special-ship-profile', 'vessel-workspace', 'tab', "Özel gemi profili"],
  ['operations-workspace', 'voyage-center', 'page', "Operasyon çalışma alanı"],
  ['voyage-live', 'voyage-center', 'page', "Sefer merkezi"],
  ['arrival-readiness', 'arrival-departure', 'tab', "Varışa hazırlık"],
  ['departure-signoff', 'arrival-departure', 'tab', "Kalkış hazırlığı ve Kaptan kararı"],
  ['ship-operations', 'ship-logs', 'page', "Gemi operasyon kayıtları"],
  ['noon-report', 'noon', 'page', "Öğle raporu"],
  ['deck-daily-log', 'ship-logs', 'tab', "Güverte günlük kaydı"],
  ['engine-daily-log', 'ship-logs', 'tab', "Makine günlük kaydı"],
  ['colreg-navigation', 'ship-logs', 'tab', "COLREG ve seyir kayıtları"],
  ['watch-handover', 'ship-logs', 'tab', "Vardiya devri"],
  ['fuel-bunker-log', 'fuel-rob', 'page', "Yakıt, ikmal ve ROB"],
  ['port-activity-sof', 'arrival-departure', 'tab', "Liman faaliyeti ve SOF"],
  ['environmental-ops', 'environment-downtime', 'tab', "Çevre operasyonları"],
  ['operational-downtime', 'environment-downtime', 'tab', "Operasyonel duruşlar"],
  ['cargo-applicability', 'cargo-readiness', 'page', "Yük uygulanabilirliği"],
  ['imdg-control', 'cargo-readiness', 'tab', "IMDG yük kontrolü"],
  ['bulk-cargo-readiness', 'cargo-readiness', 'tab', "Dökme yük hazırlığı"],
  ['tug-workspace', 'tug-center', 'page', "Römorkör çalışma alanı"],
  ['tug-command', 'tug-center', 'tab', "Römorkör merkezi"],
  ['tug-job-board', 'tug-jobs', 'page', "İş panosu"],
  ['tug-job-intake', 'tug-jobs', 'action', "İş talebi"],
  ['tug-assignment', 'tug-jobs', 'action', "Römorkör atama"],
  ['tug-readiness', 'tug-prep', 'page', "Römorkör hazırlık kapısı"],
  ['tug-equipment-readiness', 'tug-prep', 'tab', "Çekme ekipmanı hazırlığı"],
  ['tug-crew-readiness', 'tug-prep', 'tab', "Römorkör mürettebat yetkinliği"],
  ['towage-plan', 'towage', 'tab', "Römorkaj operasyon planı"],
  ['towage-risk-briefing', 'towage', 'tab', "Römorkaj risk ve brifing"],
  ['towage-execution', 'towage', 'tab', "Römorkaj operasyon yürütme"],
  ['tug-daily-log', 'tug-log', 'page', "Römorkör günlük defteri"],
  ['tug-operation-history', 'tug-log', 'tab', "Römorkör operasyon geçmişi"],
  ['tug-operations-offline', 'tug-log', 'tab', "Römorkör çevrimdışı operasyonlar"],
  ['safety-workspace', 'safety-overview', 'page', "Emniyet çalışma alanı"],
  ['safety-events', 'safety-reports', 'page', "Olaylar ve ramak kala"],
  ['confidential-reporting', 'safety-reports', 'action', "Gizli bildirim"],
  ['voice-event-draft', 'safety-reports', 'action', "Sesli olay taslağı"],
  ['safety-digital-twin', 'safety-overview', 'tab', "Kayıtlı emniyet durumu"],
  ['ptw-center', 'permits', 'page', "İş izinleri"],
  ['high-risk-work', 'permits', 'tab', "Yüksek riskli işler"],
  ['risk-assessment', 'risk', 'page', "Risk değerlendirmesi"],
  ['risk-template-library', 'risk', 'tab', "Risk şablon kütüphanesi"],
  ['management-of-change', 'moc', 'page', "Değişiklik yönetimi"],
  ['recognition-review', 'barriers-culture', 'tab', "Takdir önerileri"],
  ['safety-barrier-health', 'barriers-culture', 'page', "Emniyet bariyerleri"],
  ['safety-culture-pulse', 'barriers-culture', 'tab', "Emniyet kültürü ölçümleri"],
  ['emergency-readiness', 'emergency', 'page', "Acil durum hazırlığı"],
  ['dangerous-goods-response', 'emergency', 'tab', "Tehlikeli yük müdahalesi"],
  ['technical-workspace', 'technical-overview', 'page', "Teknik hazırlık"],
  ['pms-command-center', 'technical-overview', 'tab', "PMS komuta merkezi"],
  ['job-pool', 'maintenance-jobs', 'page', "Bakım iş havuzu"],
  ['maintenance-history', 'maintenance-jobs', 'tab', "Bakım geçmişi"],
  ['work-order-center', 'maintenance-jobs', 'tab', "İş emirleri"],
  ['defects', 'defect-actions', 'page', "Arızalar ve önlemler"],
  ['service-engineer-report', 'service-reports', 'page', "Servis ve mühendis raporları"],
  ['drydock-planning', 'drydock', 'page', "Havuzlama planlaması"],
  ['asset-reliability', 'reliability', 'page', "Varlık güvenilirliği"],
  ['qr-asset-scan', 'equipment-meters', 'action', "Ekipman kodu tara"],
  ['running-hours-meter', 'equipment-meters', 'page', "Çalışma saati ve sayaç kayıtları"],
  ['condition-monitoring', 'reliability', 'tab', "Durum izleme"],
  ['reliability-analytics', 'reliability', 'tab', "Güvenilirlik analitiği"],
  ['critical-spares', 'spares-stock', 'tab', "Kritik yedekler ve talepler"],
  ['spare-parts-catalog', 'spares-stock', 'tab', "Yedek parça kataloğu"],
  ['inventory-stock', 'spares-stock', 'page', "Envanter ve stok"],
  ['supplier-order-tracking', 'purchasing', 'page', "Tedarikçi ve sipariş takibi"],
  ['people-workspace', 'crew-people', 'page', "Personel ve organizasyon"],
  ['crew-assignments', 'crew-people', 'tab', "Atama ve giriş/çıkış"],
  ['crew-rotation-planner', 'crew-people', 'tab', "Mürettebat rotasyon planı"],
  ['competency-pool', 'competence', 'page', "Personel yetkinlik havuzu"],
  ['competency-management', 'competence', 'tab', "Yetkinlik yönetimi"],
  ['crew-competence', 'competence', 'tab', "Mürettebat yeterlilik özeti"],
  ['ocimf-crew-matrix', 'competence', 'tab', "OCIMF mürettebat matrisi"],
  ['crew-eligibility', 'fitness', 'page', "Göreve uygunluk"],
  ['emergency-role-readiness', 'emergency', 'tab', "Acil durum rol hazırlığı"],
  ['watchkeeping', 'watch-rest', 'page', "Vardiya ve dinlenme"],
  ['fatigue-intelligence', 'watch-rest', 'tab', "Yorgunluk ve çalışma/dinlenme"],
  ['seafarer-welfare', 'welfare', 'page', "Denizci refahı ve MLC kayıtları"],
  ['certificate-command-center', 'certificates', 'page', "Sertifika merkezi"],
  ['renewal-workflow', 'certificates', 'action', "Sertifika yenileme"],
  ['pre-survey-checklist', 'surveys-psc', 'tab', "Sörvey öncesi kontrol listesi"],
  ['survey-planner', 'surveys-psc', 'page', "Sörvey planlayıcı"],
  ['cert-document-register', 'certificates', 'tab', "Sertifika ve belge kaydı"],
  ['statutory-readiness', 'certificates', 'filter', "Sörvey ve kanuni sertifikalar"],
  ['psc-readiness-2026', 'surveys-psc', 'tab', "PSC hazırlık kayıtları"],
  ['ism-certification', 'certificates', 'filter', "ISM sertifikaları"],
  ['mlc-certification', 'certificates', 'filter', "MLC sertifikaları"],
  ['isps-security', 'certificates', 'filter', "ISPS sertifikaları"],
  ['bwm-compliance', 'statutory-records', 'tab', "Balast suyu kayıtları"],
  ['loadline-control', 'statutory-records', 'tab', "Yükleme sınırı kayıtları"],
  ['environmental-records', 'statutory-records', 'page', "MARPOL ve çevre kayıtları"],
  ['regulatory-library', 'regulatory-center', 'page', "Uyum merkezi"],
  ['compliance-workspace', 'regulatory-center', 'tab', "Uyum çalışma alanı"],
  ['regulatory-control', 'regulatory-center', 'tab', "Mevzuat kontrol merkezi"],
  ['unified-regulatory', 'regulatory-center', 'tab', "Birleşik mevzuat kontrol merkezi"],
  ['regulatory-coverage-matrix', 'regulatory-center', 'tab', "Mevzuat kapsama matrisi"],
  ['requirement-master', 'requirements-controls', 'page', "Gereksinim ana kaydı"],
  ['regulatory-trace', 'requirements-controls', 'tab', "Mevzuat izlenebilirliği"],
  ['sources', 'regulatory-center', 'tab', "Kaynaklar"],
  ['requirements', 'requirements-controls', 'page', "Gereksinimler"],
  ['regulatory-review', 'regulatory-admin', 'tab', "Regülasyon uzman incelemesi"],
  ['regulatory-source-governance', 'regulatory-admin', 'page', "Mevzuat kaynak yönetişimi"],
  ['future-regulation-sandbox', 'regulatory-center', 'tab', "Gelecekteki kural denemesi"],
  ['applicability', 'applicability-page', 'page', "Uygulanabilirlik"],
  ['why-engine', 'applicability-page', 'tab', "Uygulanabilirlik gerekçeleri"],
  ['verification-gates', 'applicability-page', 'tab', "Doğrulama adımları"],
  ['applicability-rule-builder', 'regulatory-admin', 'tab', "Uygulanabilirlik kuralları"],
  ['regulatory-schema', 'regulatory-admin', 'tab', "Ortak mevzuat şeması"],
  // QA-030 (UAT 29.12.2026): no longer a menu view; reached from Settings › Parameters (SettingsNav) only. 'topbar' views are never listed in the sidebar.
  ['regulatory-ai-governance', 'regulatory-admin', 'topbar', "Mevzuatta yapay zekâ sınırları"],
  ['operational-control-library', 'requirements-controls', 'tab', "Operasyonel kontroller"],
  ['ism-requirements', 'requirements-controls', 'filter', "ISM gereksinim kütüphanesi"],
  ['ism-atomic', 'requirements-controls', 'filter', "ISM atomik kontrolleri"],
  ['ism-complete-map', 'requirements-controls', 'filter', "ISM tam ürün haritası"],
  ['solas-control', 'requirements-controls', 'filter', "SOLAS kontrol kütüphanesi"],
  ['solas-chapters', 'requirements-controls', 'filter', "SOLAS bölüm haritası"],
  ['stcw-control', 'requirements-controls', 'filter', "STCW kontrol kütüphanesi"],
  ['mlc-control', 'requirements-controls', 'filter', "MLC kontrol kütüphanesi"],
  ['marpol-control', 'requirements-controls', 'filter', "MARPOL kontrol kütüphanesi"],
  ['regulatory-corpus', 'regulatory-center', 'tab', "Denizcilik mevzuat külliyatı"],
  ['regulatory-change-register', 'regulatory-center', 'tab', "Mevzuat değişiklik sicili"],
  ['regulatory-versioning', 'regulatory-center', 'tab', "Mevzuat versiyonları"],
  ['regulatory-impact', 'regulatory-center', 'tab', "Mevzuat değişiklik etkisi"],
  ['regulatory-change-radar', 'regulatory-center', 'tab', "Mevzuat değişiklik radarı"],
  ['audit-ready', 'audit-evidence', 'page', "Denetime hazır iz"],
  ['inspection-memory', 'audit-evidence', 'tab', "Denetim geçmişi"],
  ['assurance-review', 'audit-evidence', 'tab', "Denetim ve bulgu inceleme"],
  ['auditor-mode', 'audit-evidence', 'role', "Denetçi görünümü"],
  ['industry-assurance', 'audit-evidence', 'tab', "Endüstri güvencesi (SIRE 2.0)"],
  ['controlled-knowledge', 'controlled-documents', 'page', "Kontrollü bilgi merkezi"],
  ['evidence-quality', 'audit-evidence', 'tab', "Kanıt kalitesi"],
  ['data-trust-center', 'regulatory-admin', 'tab', "Veri güven merkezi"],
  ['document-compare', 'controlled-documents', 'action', "Doküman revizyon karşılaştırma"],
  ['cyber-readiness', 'cyber', 'page', "Siber hazırlık"],
  ['cyber-control', 'cyber', 'tab', "Siber kontroller"],
  ['cyber-incident', 'cyber', 'tab', "Siber olaylar"],
  ['management-review', 'management-review-page', 'page', "Yönetim gözden geçirmesi"],
  ['management-governance', 'management-review-page', 'tab', "Yönetim kararları ve takip"],
  ['executive-dashboard', 'today', 'role', "Yönetim panosu"],
  ['fleet-dashboard', 'fleet-overview', 'tab', "Filo genel bakış"],
  ['master-dashboard', 'today', 'role', "Kaptan panosu"],
  ['dpa-dashboard', 'today', 'role', "DPA panosu"],
  ['chief-engineer-dashboard', 'today', 'role', "Başmühendis panosu"],
  ['chief-officer-dashboard', 'today', 'role', "Birinci zabit panosu"],
  ['crew-dashboard', 'today', 'role', "Mürettebat panosu"],
  ['auditor-dashboard', 'today', 'role', "Denetçi panosu"],
  ['admin-dashboard', 'today', 'role', "Sistem yöneticisi panosu"],
  ['safety-command', 'today', 'role', "Emniyet komuta"],
  ['dpa-bridge', 'today', 'role', "DPA köprüsü"],
  ['masters-command', 'today', 'role', "Kaptan komuta ekranı"],
  ['safety-intelligence', 'safety-overview', 'tab', "Emniyet kontrol durumu"],
  ['safety-performance', 'fleet-safety-analysis', 'page', "Emniyet performansı"],
  ['fleet-control-tower', 'fleet-overview', 'tab', "Filo kontrol kulesi"],
  ['fleet-risk-clusters', 'fleet-safety-analysis', 'tab', "Filo risk örüntüleri"],
  ['fleet-learning', 'fleet-safety-analysis', 'tab', "Filo öğrenme"],
  ['cyber-readiness-dashboard', 'cyber', 'tab', "Filo siber hazırlığı"],
  ['analytics-reports', 'reports', 'page', "Raporlar"],
  ['report-builder', 'reports', 'action', "Rapor tasarımcısı"],
  ['metric-catalog', 'metrics', 'page', "Gösterge kataloğu"],
  ['companies', 'companies-page', 'page', "Şirketler"],
  ['user-admin', 'companies-users', 'page', "Kullanıcılar ve yetkiler"],
  ['permission-matrix', 'companies-users', 'tab', "Yetki matrisi ve gruplar"],
  ['tenant-configuration', 'system-definitions', 'page', "Parametreler ve sistem tanımları"],
  ['system-lookups', 'code-lists', 'page', "Kod listeleri ve ek alanlar"],
  ['system-branding', 'system-definitions', 'tab', "Marka ve görünüm"],
  ['integration-hub', 'integrations', 'page', "Entegrasyon merkezi"],
  ['connector-catalog', 'integrations', 'tab', "Bağlantı tanımları"],
  ['integration-mapping', 'integrations', 'tab', "Alan eşlemeleri"],
  ['integration-events', 'integrations', 'tab', "Veri alışverişi kayıtları"],
  ['workflow-engine', 'workflow-notifications', 'page', "İş akışı ve onaylar"],
  ['notification-escalation', 'notification-escalation-page', 'page', "Bildirimler"],
  ['system-health', 'system-status', 'page', "Sistem sağlığı"],
  ['production-readiness', 'system-status', 'tab', "Canlı kullanıma geçiş kontrolü"],
  ['audit', 'system-status', 'tab', "İşlem geçmişi"],
  ['role-uat', 'project-pilot', 'tab', "Rol UAT kayıtları"],
  ['pilot-gate', 'project-pilot', 'tab', "Pilot go/no-go incelemesi"],
  ['pilot-program', 'project-pilot', 'tab', "Pilot program haftaları ve değer raporu"],
  ['pilot-mode', 'project-pilot', 'page', "Pilot genel görünümü"],
  ['customer-value', 'project-pilot', 'tab', "Ölçülen değer"],
  ['tug-demo-journey', 'project-pilot', 'tab', "Römorkör demo yolculuğu"],
]
// Destinations that are not in the PO's 199-row export: each joins the page that delivers the same work.
const extraRows: [key: string, page: string, placement: MenuPlacement][] = [
  ['action-plan', 'safety-reports', 'tab'],
  ['tug-weather', 'tug-prep', 'tab'],
  // PS-VDR-AN-01: voyage data recorder (device profiles, preservation of an event's recording) is a view of Olaylar ve bildirimler.
  ['vdr', 'safety-reports', 'tab'],
  // UAT5 design 004 "Emniyet kayıtları": the cross-type list is a view of Emniyet genel bakış ("kayıtlı emniyet durumu").
  ['safety-register', 'safety-overview', 'tab'],
  ['risk-register', 'risk', 'tab'], ['risk-periodic-review', 'risk', 'tab'], ['risk-control-matrix', 'risk', 'tab'],
  ['reward-and-incentive', 'barriers-culture', 'tab'], ['idea-inbox', 'barriers-culture', 'tab'], ['idea-evaluation', 'barriers-culture', 'tab'],
  ['idea-benefit', 'barriers-culture', 'tab'], ['idea-history', 'barriers-culture', 'tab'], ['idea-new', 'barriers-culture', 'action'],
  ['crew-hr-dashboard', 'crew-people', 'tab'], ['position-definitions', 'crew-people', 'tab'], ['crew', 'crew-people', 'tab'], ['crew-certificates', 'crew-people', 'tab'],
  ['training-position-matrix', 'competence', 'tab'], ['training-plan', 'competence', 'tab'], ['crew-qualification-review', 'competence', 'tab'],
  ['safe-manning', 'fitness', 'tab'],
  ['maintenance', 'maintenance-jobs', 'tab'], ['equipment', 'equipment-meters', 'tab'],
  ['import', 'integrations', 'tab'], ['data-reconciliation', 'integrations', 'tab'],
  // IDENTITY-LOCAL-01: built-in identity administration, tenancy/platform and the user's own account.
  // MD-01: vessel and tug definitions.
  ['vessel-registry', 'vessels-tugs', 'page'], ['fleet-groups', 'fleet-groups-page', 'page'], ['vessel-types', 'vessel-types-page', 'page'], ['part-catalog', 'part-catalog-page', 'page'], ['training-types', 'training-types-page', 'page'], ['credential-types', 'credential-types-page', 'page'], ['equipment-types', 'equipment-types-page', 'page'], ['setup-checklist', 'setup-checklist-page', 'page'],
  // OFF-09: offline policies (customer setting) are a tab of the system definitions page.
  ['offline-policy-settings', 'system-definitions', 'tab'],
  // NP-03: due-date reminder rules sit beside the workflow and its notifications.
  ['due-notices', 'workflow-notifications', 'tab'],
  // NP-07: the mobile approval inbox, a view of the own inbox.
  ['approval-inbox', 'inbox', 'tab'],
  // NP-11: the Master's review beside the management review; appraisals beside the training plan.
  ['master-sms-review', 'management-review-page', 'tab'], ['crew-appraisals', 'competence', 'tab'], ['appraisal-templates', 'appraisal-templates-page', 'page'],
  // NP-06: the own profile page; drafts and correction requests are reviewed beside the crew list. NP-09: starter templates beside the risk library.
  ['my-profile', 'my-profile-page', 'page'], ['self-service-reviews', 'crew-people', 'tab'], ['risk-starters', 'risk', 'tab'],
  // NP-12 purchasing and stock.
  ['purchase-requisitions', 'purchasing', 'tab'], ['purchase-rfqs', 'purchasing', 'tab'], ['purchase-orders', 'purchasing', 'tab'], ['stock-ledger', 'spares-stock', 'tab'],
  ['supplier-master', 'suppliers-page', 'tab'], ['stock-locations', 'stock-locations-page', 'page'], ['purchase-approval-limits', 'purchase-approval-limits-page', 'page'],
  // NP-13 finance and supplier portal.
  ['finance-invoices', 'finance', 'page'], ['finance-budgets', 'finance', 'tab'], ['supplier-portal-links', 'finance', 'tab'], ['finance-settings', 'finance-settings-page', 'page'],
  // NP-14 payroll and crew expenses.
  // NP-08 read-only API keys beside the integration profiles; NP-15 AIS positions as a view of the fleet overview.
  ['api-keys', 'integrations', 'tab'], ['ais-map', 'fleet-overview', 'tab'],
  ['payroll', 'payroll-page', 'page'], ['payroll-expenses', 'payroll-page', 'tab'], ['payroll-allotments', 'payroll-page', 'tab'], ['wage-scales', 'wage-scales-page', 'page'],
  // RAD-005: the fleet digital infrastructure inventory is a view of the cyber security page.
  ['digital-assets', 'cyber', 'tab'],
  // RAD-003-B: the fleet cyber resilience center (restore tests of every vessel) is a view of the cyber security page.
  ['cyber-resilience', 'cyber', 'tab'],
  // RAD-012: emission regulation applicability.
  ['emission-applicability', 'applicability-page', 'tab'],
  // NP-05: energy and emissions with the waste balance; the factor sets among the definitions.
  ['emissions', 'energy-emissions', 'page'], ['emission-factors', 'emission-factors-page', 'page'],
  ['ports', 'ports-page', 'page'], ['suppliers', 'suppliers-page', 'page'], ['ptw-work-types', 'ptw-work-types-page', 'page'], ['required-certificates', 'required-certificates-page', 'page'],
  ['identity-admin', 'companies-users', 'tab'], ['platform-admin', 'companies-users', 'tab'], ['account', 'companies-users', 'tab'],
]

// PO 16.12.2026: a view that carries the name of its page IS the page. It is what the page row opens (whenever the caller may open it) and is
// not listed a second time under that row.
export const pageNamedViews: ReadonlySet<string> = new Set(['fleet-dashboard', 'voyage-live', 'tug-command', 'ptw-center', 'risk-assessment', 'emergency-readiness', 'crew',
  'crew-eligibility', 'watchkeeping', 'applicability', 'management-review', 'user-admin', 'tenant-configuration', 'suppliers', 'emissions', 'emission-factors',
  // PO6-C (PO UAT 23.12.2026): "Gemi çalışma alanı" opened a page titled "Gemim"; the vessel workspace view now carries the page name.
  'my-vessel',
  // QA-034 (UAT 29.12.2026): the Finance page now carries its page title "Faturalar ve ödemeler" / "Invoices and payments", the name of its invoice view.
  'finance-invoices'])

const placementOrder: Record<MenuPlacement, number> = { page: 0, tab: 1, filter: 2, role: 3, action: 4, topbar: 5, mobile: 6 }
/** Every view, sheet rows first, then the extra destinations. */
export const menuViews: readonly MenuView[] = Object.freeze([
  ...sheetRows.map(([key, page, placement, formerName]) => Object.freeze({ key, page, placement, formerName, source: 'sheet' as const })),
  ...extraRows.map(([key, page, placement]) => Object.freeze({ key, page, placement, formerName: null, source: 'extra' as const })),
])
/** Route keys of the 199 Eşleme rows (sheet order). */
export const sheetKeys: readonly string[] = Object.freeze(sheetRows.map(row => row[0]))

export const menuGroups: readonly MenuGroup[] = Object.freeze(groupRows.map(([key, section, label]) => Object.freeze({ key, section, label })))
export const menuPages: readonly MenuPage[] = Object.freeze(pageRows.map(([id, section, group, label, vessel, audience]) => Object.freeze({
  id, section, group, label, vessel, audience,
  // The view named like the page first, then landing views, tabs, filters, role views and actions; sheet order inside each kind.
  views: Object.freeze(menuViews.filter(view => view.page === id).map((view, index) => ({ view, index }))
    .sort((a, b) => Number(pageNamedViews.has(b.view.key)) - Number(pageNamedViews.has(a.view.key)) || placementOrder[a.view.placement] - placementOrder[b.view.placement] || a.index - b.index).map(item => item.view)),
})))
export const menuSections: readonly MenuSection[] = Object.freeze(sectionRows.map(([key, label]) => Object.freeze({ key, label, pages: Object.freeze(menuPages.filter(page => page.section === key)) })))
/** Sections pinned to the foot of the rail. */
export const footerSectionKeys: readonly MenuSectionKey[] = Object.freeze(['settings'])

// DESIGN-04: views that are one thing to the reader. The first authorized view of a group is its only sidebar row (none when the
// page has no other view); the others are opened inside the page:
//   tabs  – the dashboard row of Bugün (EnterpriseChrome, PageViews.tsx),
//   chips – toggle chips under the page path,
//   local – the screen itself already lists these views as its sub-pages under the row (localViews).
export type MenuViewGroupKind = 'tabs' | 'chips' | 'local'
export type MenuViewGroup = Readonly<{ page: string; kind: MenuViewGroupKind; keys: readonly string[] }>
const viewGroupRows: [page: string, kind: MenuViewGroupKind, keys: string[]][] = [
  ['today', 'tabs', menuViews.filter(view => view.page === 'today' && ['page', 'tab', 'role'].includes(view.placement)).map(view => view.key)],
  ['inbox', 'chips', ['mobile-task-center', 'approval-inbox', 'safety-inbox', 'my-safety-impact', 'recommendation-inbox']],
  ['vessel-workspace', 'chips', ['vessel-type-hub', 'tanker-workspace', 'oil-tanker-workspace', 'chemical-tanker-workspace', 'gas-tanker-workspace', 'bulk-workspace', 'container-workspace', 'special-ship-profile']],
  // Two views of one page: the page row and one lone row under it said the same thing twice, so both stand in the page.
  ['voyage-center', 'chips', ['voyage-live', 'operations-workspace']],
  ['tug-center', 'chips', ['tug-command', 'tug-workspace']],
  ['permits', 'chips', ['ptw-center', 'high-risk-work']],
  ['fitness', 'chips', ['crew-eligibility', 'safe-manning']],
  ['watch-rest', 'chips', ['watchkeeping', 'fatigue-intelligence']],
  ['management-review-page', 'chips', ['management-review', 'management-governance', 'master-sms-review']],
  ['certificates', 'chips', ['certificate-command-center', 'statutory-readiness', 'ism-certification', 'mlc-certification', 'isps-security']],
  ['regulatory-center', 'chips', ['regulatory-library', 'compliance-workspace', 'regulatory-control', 'unified-regulatory', 'regulatory-coverage-matrix']],
  ['regulatory-center', 'chips', ['regulatory-change-register', 'regulatory-versioning', 'regulatory-impact', 'regulatory-change-radar', 'future-regulation-sandbox']],
  ['requirements-controls', 'chips', ['requirement-master', 'ism-requirements', 'ism-atomic', 'ism-complete-map', 'solas-control', 'solas-chapters', 'stcw-control', 'mlc-control', 'marpol-control']],
  ['risk', 'local', ['risk-register', 'risk-periodic-review', 'risk-control-matrix']],
  ['barriers-culture', 'local', ['idea-inbox', 'idea-new', 'idea-evaluation', 'idea-benefit', 'idea-history']],
]
export const menuViewGroups: readonly MenuViewGroup[] = Object.freeze(viewGroupRows.map(([page, kind, keys]) => Object.freeze({ page, kind, keys: Object.freeze(keys) })))

const viewByKey = new Map(menuViews.map(view => [view.key, view]))
const pageById = new Map(menuPages.map(page => [page.id, page]))
export function menuPage(id: string): MenuPage | null { return pageById.get(id) ?? null }
export function menuGroup(key: string | null): MenuGroup | null { return key ? menuGroups.find(group => group.key === key) ?? null : null }
export function menuSection(key: string): MenuSection | null { return menuSections.find(section => section.key === key) ?? null }

// Screens whose page is delivered under another route key (detail screens, record pages, vessel-only lens addresses).
const screenKeys: Record<string, string> = {
  'crew-roster': 'crew', 'crew-profile': 'crew', 'equipment-hierarchy': 'equipment', 'maintenance-plan': 'maintenance', 'excel-migration': 'import',
  'vessel-compliance-passport': 'fleet', 'tug-job-detail': 'tug-job-board', 'equipment-component-profile': 'equipment',
  'ptw-application': 'ptw-center', 'ptw-hazard-controls': 'ptw-center', 'ptw-isolation': 'ptw-center', 'ptw-gas-check': 'ptw-center', 'ptw-approval': 'ptw-center', 'ptw-closeout': 'ptw-center',
  'control-effectiveness': 'safety-barrier-health', 'ship-demo': 'tug-demo-journey', 'dynamic-fields': 'system-lookups', 'saved-reports': 'analytics-reports', 'scheduled-reports': 'analytics-reports',
  'user-groups': 'permission-matrix', 'users-mfa': 'user-admin',
}
/** The menu route key of an opened screen ID, or null when the screen has no place in the menu (help, invitations). */
export function screenMenuKey(screen: string): string | null {
  const key = screenKeys[screen] ?? screen
  return viewByKey.has(key) ? key : null
}

export type MenuPlace = { section: MenuSection; group: MenuGroup | null; page: MenuPage; view: MenuView }
/** Section, group, page and view of a route key, or null when the key has no place in the menu. */
export function menuPlace(key: string | null | undefined): MenuPlace | null {
  const view = key ? viewByKey.get(key) : undefined
  const page = view ? pageById.get(view.page) : undefined
  const section = page ? menuSection(page.section) : null
  return view && page && section ? { section, group: menuGroup(page.group), page, view } : null
}

export type VesselKind = 'Ship' | 'Tug' | null
/** Whether a page fits the selected vehicle. No vehicle selected: every page stays (its screens ask for one as before). */
export function pageFitsVessel(page: MenuPage, kind: VesselKind): boolean {
  if (!kind || !page.vessel) return true
  return page.vessel === 'tug' ? kind === 'Tug' : kind === 'Ship'
}

export type AuthorizedItem = { key: string; href: string }
export type VisibleView = { view: MenuView; href: string }
export type VisiblePage = { page: MenuPage; href: string; landing: VisibleView; views: readonly VisibleView[] }
export type VisibleSection = { section: MenuSection; pages: readonly VisiblePage[] }
const shown: readonly MenuPlacement[] = ['page', 'tab', 'filter', 'role', 'action']
/**
 * The pages a caller sees: only views whose key the server projected (items), only pages that fit the selected vehicle.
 * A page needs a landing view (page, tab, filter or role view); an action alone never makes a page appear.
 */
export function visibleMenu(items: readonly AuthorizedItem[], kind: VesselKind): VisibleSection[] {
  const hrefs = new Map(items.map(item => [item.key, item.href]))
  return menuSections.map(section => ({ section, pages: section.pages.flatMap(page => {
    if (!pageFitsVessel(page, kind)) return []
    const views = page.views.flatMap(view => shown.includes(view.placement) && hrefs.has(view.key) ? [{ view, href: hrefs.get(view.key)! }] : [])
    const landing = views.find(item => item.view.placement !== 'action')
    return landing ? [{ page, href: landing.href, landing, views }] : []
  }) })).filter(section => section.pages.length > 0)
}

/** The authorized views of the group that holds this route key, in group order; null when the key belongs to no group. */
export function visibleViewGroup(page: VisiblePage, key: string | null | undefined): { kind: MenuViewGroupKind; views: readonly VisibleView[] } | null {
  const group = menuViewGroups.find(entry => entry.page === page.page.id && !!key && entry.keys.includes(key))
  return group ? { kind: group.kind, views: group.keys.flatMap(member => page.views.find(view => view.view.key === member) ?? []) } : null
}
/** Sidebar rows of an open page: its ungrouped views and the first authorized view of every group, each with the keys it stands for. */
export function sidebarViews(page: VisiblePage): { view: VisibleView; keys: readonly string[] }[] {
  return page.views.flatMap(view => {
    const group = visibleViewGroup(page, view.view.key)
    if (!group) return [{ view, keys: [view.view.key] }]
    return group.views[0] === view ? [{ view, keys: group.views.map(member => member.view.key) }] : []
  })
}
/** Rows listed under the open page: none when the page has a single row, and never the view that the page row itself is (pageNamedViews). */
export function sidebarChildren(page: VisiblePage): { view: VisibleView; keys: readonly string[] }[] {
  const rows = sidebarViews(page)
  return rows.length < 2 ? [] : rows.filter(row => row.view !== page.landing || !pageNamedViews.has(row.view.view.key))
}
