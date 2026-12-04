using System.Globalization;
using System.Text;

namespace Poseidon.Api;

// DEV-022 / QA follow-up: global search matches an authorized destination by its route key or by
// the TR/EN display labels the UI shows for it (search result label and sidebar menu label).
// Source of truth is the frontend catalog (frontend/src/i18n/messages/{tr,en}.json resolved through
// WorkspaceSearch.tsx, workspace-lens-api.ts and EnterpriseChrome.tsx); WorkspaceDestinationLabelSyncTests
// fails when this map drifts. Labels are matched only for destinations already in the actor's scope.
internal static class WorkspaceDestinationLabels
{
    internal static readonly IReadOnlyDictionary<string, string[]> Labels = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        ["today"] = ["Bugün", "Today"],
        ["companies"] = ["Şirketler", "Companies"],
        ["fleet"] = ["Filo", "Fleet"],
        ["audit"] = ["İşlem geçmişi", "Action history"],
        ["audit-ready"] = ["Denetime hazır iz", "Audit-ready trace"],
        ["executive-dashboard"] = ["Yönetim panosu", "Management dashboard"],
        ["command-center"] = ["Komuta merkezi", "Command center"],
        ["production-home"] = ["Operasyonel komuta ana sayfası", "Operational command home"],
        ["command-bridge"] = ["Komuta köprüsü", "Command bridge"],
        ["fleet-dashboard"] = ["Filo genel bakış", "Fleet overview"],
        ["vessel-dashboard"] = ["Gemi genel bakış", "Vessel overview"],
        ["master-dashboard"] = ["Kaptan panosu", "Master dashboard"],
        ["dpa-dashboard"] = ["DPA panosu", "DPA dashboard"],
        ["chief-engineer-dashboard"] = ["Başmühendis panosu", "Chief engineer dashboard"],
        ["chief-officer-dashboard"] = ["Birinci zabit panosu", "Chief officer dashboard"],
        ["crew-dashboard"] = ["Mürettebat panosu", "Crew dashboard"],
        ["auditor-dashboard"] = ["Denetçi panosu", "Auditor dashboard"],
        ["admin-dashboard"] = ["Sistem yöneticisi panosu", "Administrator dashboard"],
        ["regulatory-library"] = ["Uyum merkezi", "Compliance center"],
        ["compliance-workspace"] = ["Uyum çalışma alanı", "Compliance workspace"],
        ["regulatory-control"] = ["Mevzuat kontrol merkezi", "Regulatory control center"],
        ["unified-regulatory"] = ["Birleşik mevzuat kontrol merkezi", "Unified regulatory control center"],
        ["regulatory-coverage-matrix"] = ["Mevzuat kapsama matrisi", "Regulatory coverage matrix"],
        ["requirement-master"] = ["Gereksinim ana kaydı", "Requirement master"],
        ["regulatory-trace"] = ["Mevzuat izlenebilirliği", "Regulatory traceability"],
        ["applicability"] = ["Uygulanabilirlik", "Applicability"],
        ["regulatory-source-governance"] = ["Mevzuat kaynak yönetişimi", "Regulatory source governance"],
        ["ism-requirements"] = ["ISM gereksinim kütüphanesi", "ISM requirement library"],
        ["ism-atomic"] = ["ISM atomik kontrolleri", "ISM atomic controls"],
        ["ism-complete-map"] = ["ISM tam ürün haritası", "ISM complete product map"],
        ["solas-control"] = ["SOLAS kontrol kütüphanesi", "SOLAS control library"],
        ["solas-chapters"] = ["SOLAS bölüm haritası", "SOLAS chapter map"],
        ["stcw-control"] = ["STCW kontrol kütüphanesi", "STCW control library"],
        ["mlc-control"] = ["MLC kontrol kütüphanesi", "MLC control library"],
        ["marpol-control"] = ["MARPOL kontrol kütüphanesi", "MARPOL control library"],
        ["regulatory-corpus"] = ["Denizcilik mevzuat külliyatı", "Maritime regulatory corpus"],
        ["regulatory-schema"] = ["Ortak mevzuat şeması", "Common regulatory schema"],
        ["regulatory-change-register"] = ["Mevzuat değişiklik sicili", "Regulatory change register"],
        ["regulatory-versioning"] = ["Mevzuat versiyonları", "Regulatory versions"],
        ["regulatory-impact"] = ["Mevzuat değişiklik etkisi", "Regulatory change impact"],
        ["regulatory-change-radar"] = ["Mevzuat değişiklik radarı", "Regulatory change radar"],
        ["my-vessel"] = ["Gemim", "My vessel"],
        ["tug-workspace"] = ["Römorkör çalışma alanı", "Tug workspace"],
        ["operations-workspace"] = ["Operasyon çalışma alanı", "Operations workspace"],
        ["ship-operations"] = ["Gemi operasyon kayıtları", "Ship operation records"],
        ["vessel-type-hub"] = ["Gemi tipleri", "Vessel types"],
        ["tanker-workspace"] = ["Tankerler", "Tankers"],
        ["oil-tanker-workspace"] = ["Petrol tankerleri", "Oil tankers"],
        ["chemical-tanker-workspace"] = ["Kimyasal tankerler", "Chemical tankers"],
        ["gas-tanker-workspace"] = ["Gaz tankerleri", "Gas tankers"],
        ["bulk-workspace"] = ["Dökme yük gemileri", "Bulk carriers"],
        ["container-workspace"] = ["Konteyner gemileri", "Container ships"],
        ["special-ship-profile"] = ["Özel gemi profili", "Special ship profile"],
        ["voyage-live"] = ["Sefer merkezi", "Voyage center"],
        ["arrival-readiness"] = ["Varışa hazırlık", "Arrival preparation"],
        ["environmental-ops"] = ["Çevre operasyonları", "Environmental operations"],
        ["colreg-navigation"] = ["COLREG ve seyir kayıtları", "COLREG and navigation records"],
        ["watch-handover"] = ["Vardiya devri", "Watch handover"],
        ["controlled-knowledge"] = ["Kontrollü bilgi merkezi", "Controlled knowledge"],
        ["evidence-quality"] = ["Kanıt kalitesi", "Evidence quality"],
        ["integration-hub"] = ["Entegrasyon merkezi", "Integration hub"],
        ["decision-center"] = ["Karar merkezi", "Decision center"],
        ["mobile-operations"] = ["Mobil operasyon", "Mobile operations"],
        ["management-review"] = ["Yönetim gözden geçirmesi", "Management review"],
        ["pilot-mode"] = ["Pilot genel görünümü", "Pilot overview"],
        ["production-readiness"] = ["Canlı kullanıma geçiş kontrolü", "Go-live check"],
        ["psc-readiness-2026"] = ["PSC hazırlık kayıtları", "PSC preparation records"],
        ["statutory-readiness"] = ["Sörvey ve kanuni sertifikalar", "Surveys and statutory certificates"],
        ["cert-document-register"] = ["Sertifika ve belge kaydı", "Certificate and document register"],
        ["inspection-memory"] = ["Denetim geçmişi", "Inspection history"],
        ["assurance-review"] = ["Denetim ve bulgu inceleme", "Audit and finding review"],
        ["auditor-mode"] = ["Denetçi görünümü", "Auditor view"],
        ["ism-certification"] = ["ISM sertifikaları", "ISM certificates"],
        ["mlc-certification"] = ["MLC sertifikaları", "MLC certificates"],
        ["isps-security"] = ["ISPS sertifikaları", "ISPS certificates"],
        ["bwm-compliance"] = ["Balast suyu kayıtları", "Ballast water records"],
        ["loadline-control"] = ["Yükleme sınırı kayıtları", "Load line records"],
        ["environmental-records"] = ["MARPOL ve çevre kayıtları", "MARPOL and environmental records"],
        ["why-engine"] = ["Uygulanabilirlik gerekçeleri", "Applicability reasons"],
        ["operational-control-library"] = ["Operasyonel kontroller", "Operational controls"],
        ["verification-gates"] = ["Doğrulama adımları", "Verification steps"],
        ["applicability-rule-builder"] = ["Uygulanabilirlik kuralları", "Applicability rules"],
        ["cyber-incident"] = ["Siber olaylar", "Cyber incidents"],
        ["analytics-reports"] = ["Raporlar", "Reports"],
        ["metric-catalog"] = ["Gösterge kataloğu", "Metric catalog"],
        ["system-health"] = ["Sistem sağlığı", "System health"],
        ["notification-escalation"] = ["Bildirimler", "Notifications"],
        ["offline-conflict-center"] = ["Önemli çakışma merkezi", "Material conflict center"],
        ["defects"] = ["Arızalar ve önlemler", "Defects and safeguards"],
        ["work-order-center"] = ["İş emirleri", "Work orders"],
        ["critical-spares"] = ["Kritik yedekler ve talepler", "Critical spares and requisitions"],
        ["pms-command-center"] = ["PMS komuta merkezi", "PMS command center"],
        ["technical-workspace"] = ["Teknik hazırlık", "Technical readiness"],
        ["asset-reliability"] = ["Varlık güvenilirliği", "Asset reliability"],
        ["job-pool"] = ["Bakım iş havuzu", "Maintenance job pool"],
        ["maintenance-history"] = ["Bakım geçmişi", "Maintenance history"],
        ["running-hours-meter"] = ["Çalışma saati ve sayaç kayıtları", "Running hours and meter readings"],
        ["condition-monitoring"] = ["Durum izleme", "Condition monitoring"],
        ["reliability-analytics"] = ["Güvenilirlik analitiği", "Reliability analytics"],
        ["spare-parts-catalog"] = ["Yedek parça kataloğu", "Spare parts catalog"],
        ["inventory-stock"] = ["Envanter ve stok", "Inventory and stock"],
        ["supplier-order-tracking"] = ["Tedarikçi ve sipariş takibi", "Supplier and order tracking"],
        ["departure-signoff"] = ["Kalkış hazırlığı ve Kaptan kararı", "Departure readiness and Master sign-off"],
        ["regulatory-review"] = ["Regülasyon uzman incelemesi", "Regulatory SME review"],
        ["service-engineer-report"] = ["Servis ve mühendis raporları", "Service and engineer reports"],
        ["voice-event-draft"] = ["Sesli olay taslağı", "Voice event draft"],
        ["document-compare"] = ["Doküman revizyon karşılaştırma", "Document revision compare"],
        ["role-uat"] = ["Rol UAT kayıtları", "Role UAT records"],
        ["pilot-gate"] = ["Pilot go/no-go incelemesi", "Pilot go/no-go review"],
        ["pilot-program"] = ["Pilot program haftaları ve değer raporu", "Pilot program weeks and value readout"],
        ["people-workspace"] = ["Personel ve organizasyon", "People and organization"],
        ["crew-assignments"] = ["Atama ve giriş/çıkış", "Assignments and sign-on/off"],
        ["competency-pool"] = ["Personel yetkinlik havuzu", "Competence pool"],
        ["competency-management"] = ["Yetkinlik yönetimi", "Competence management"],
        ["watchkeeping"] = ["Vardiya ve dinlenme", "Watchkeeping and rest"],
        ["emergency-role-readiness"] = ["Acil durum rol hazırlığı", "Emergency role readiness"],
        ["crew-eligibility"] = ["Göreve uygunluk", "Crew eligibility"],
        ["crew-rotation-planner"] = ["Mürettebat rotasyon planı", "Crew rotation plan"],
        ["ocimf-crew-matrix"] = ["OCIMF mürettebat matrisi", "OCIMF crew matrix"],
        ["fatigue-intelligence"] = ["Yorgunluk ve çalışma/dinlenme", "Fatigue and work/rest"],
        ["user-admin"] = ["Kullanıcılar ve yetkiler", "Users and permissions"],
        ["tenant-configuration"] = ["Parametreler ve sistem tanımları", "Parameters and system definitions"],
        ["operational-downtime"] = ["Operasyonel duruşlar", "Operational downtime"],
        ["risk-assessment"] = ["Risk değerlendirmesi", "Risk assessment"],
        ["risk-template-library"] = ["Risk şablon kütüphanesi", "Risk template library"],
        ["high-risk-work"] = ["Yüksek riskli işler", "High-risk work"],
        ["safety-events"] = ["Olaylar ve ramak kala", "Safety events & near misses"],
        ["data-trust-center"] = ["Veri güven merkezi", "Data trust center"],
        ["industry-assurance"] = ["Endüstri güvencesi (SIRE 2.0)", "Industry assurance (SIRE 2.0)"],
        ["certificate-command-center"] = ["Sertifika merkezi", "Certificate center"],
        ["renewal-workflow"] = ["Sertifika yenileme", "Certificate renewal"],
        ["pre-survey-checklist"] = ["Sörvey öncesi kontrol listesi", "Pre-survey checklist"],
        ["survey-planner"] = ["Sörvey planlayıcı", "Survey planner"],
        ["tug-command"] = ["Römorkör operasyonları", "Tug operations", "Römorkör merkezi", "Tug command"],
        ["tug-job-board"] = ["Römorkör iş panosu", "Tug job board", "İş panosu", "Job board"],
        ["tug-job-intake"] = ["Römorkör iş kaydı", "Tug job intake", "İş talebi", "Job intake"],
        ["tug-assignment"] = ["Römorkör atama", "Tug assignment"],
        ["tug-readiness"] = ["Römorkör hazırlık kapısı", "Tug readiness gate"],
        ["tug-equipment-readiness"] = ["Çekme ekipmanı hazırlığı", "Tow equipment readiness"],
        ["tug-crew-readiness"] = ["Römorkör mürettebat yetkinliği", "Tug crew competence"],
        ["towage-plan"] = ["Römorkaj operasyon planı", "Towage plan"],
        ["towage-risk-briefing"] = ["Römorkaj risk ve brifing", "Towage risk and briefing"],
        ["towage-execution"] = ["Römorkaj operasyon yürütme", "Towage execution"],
        ["tug-daily-log"] = ["Römorkör günlük defteri", "Tug daily log"],
        ["tug-operation-history"] = ["Römorkör operasyon geçmişi", "Tug operation history"],
        ["tug-operations-offline"] = ["Römorkör çevrimdışı operasyonlar", "Tug offline operations"],
        ["tug-demo-journey"] = ["Römorkör demo yolculuğu", "Tug demo journey"],
        ["drydock-planning"] = ["Havuzlama planlaması", "Drydock planning"],
        ["fuel-bunker-log"] = ["Yakıt, ikmal ve ROB", "Fuel, bunker and ROB"],
        ["port-activity-sof"] = ["Liman faaliyeti ve SOF", "Port activity and SOF"],
        ["noon-report"] = ["Öğle raporu", "Noon report"],
        ["deck-daily-log"] = ["Güverte günlük kaydı", "Deck daily log"],
        ["engine-daily-log"] = ["Makine günlük kaydı", "Engine daily log"],
        ["sources"] = ["Kaynak taslakları", "Source drafts", "Kaynaklar", "Sources"],
        ["requirements"] = ["Gereksinim taslakları", "Requirement drafts", "Gereksinimler", "Requirements"],
    };

    private static readonly IReadOnlyDictionary<string, string[]> Folded =
        Labels.ToDictionary(p => p.Key, p => p.Value.Select(Fold).ToArray(), StringComparer.Ordinal);

    // Culture-independent Turkish-aware folding (65.03 paragraph 226): İ/I/ı/i -> i, lower-case,
    // NFD and combining marks removed. Same rule as the sidebar filter (foldMenuText).
    internal static string Fold(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
            builder.Append(c is 'İ' or 'I' or 'ı' ? 'i' : char.ToLowerInvariant(c));
        var decomposed = builder.ToString().Normalize(NormalizationForm.FormD);
        builder.Clear();
        foreach (var c in decomposed)
            if (CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark))
                builder.Append(c);
        return builder.ToString().Normalize(NormalizationForm.FormC).Trim();
    }

    // `needle` is already folded. Keys are ASCII route keys; folding them is equivalent to an
    // ordinal case-insensitive compare plus Turkish dotted/dotless I tolerance.
    internal static bool Matches(string key, string needle) =>
        needle.Length > 0 && (Fold(key).Contains(needle, StringComparison.Ordinal) ||
            Folded.TryGetValue(key, out var labels) && labels.Any(label => label.Contains(needle, StringComparison.Ordinal)));
}
