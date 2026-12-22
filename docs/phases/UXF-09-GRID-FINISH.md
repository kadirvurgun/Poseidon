# UXF-09 — Kalan ekranlarda standart grid ve düğme düzeni

Durum: AUTHORED_LOCALLY_VERIFIED (UX geri bildirim paketinin yerelde doğrulanmış alt paketi; canonical sprint veya sürüm kapısı değildir, bağımsız QA yapılmadı).
Dal: `feature/uxf-09-grid-finish` (taban `feature/ux-feedback-20261221` @ fe909240).
Kaynak: kullanıcı 11.12.2026 ve 23.12.2026 ("ekranlarda hâlâ grid olmayan, buton düzeni olmayan yerler var"), `docs/analysis/uxf-grid-survey-20261221.md`,
`docs/phases/UXF-07.md`, `docs/analysis/product-ux-gap-20261211.md` §2.2/§3 (UX-01, OP-01..06), `docs/reports/screen-inventory-20261203.md`.

## Tarama yöntemi
`frontend/src/App.tsx` rota tablosundaki her sayfa bileşeni ve bir düzey yerel importları tarandı: ortak grid (`EntityGrid`/`DefinitionGrid`/`ListGrid`) kullanımı,
elle yazılmış `<table>` ve `type="submit"` olup `RecordFormActions` olmayan formlar. Kayıt içi ayrıntı tabloları (matris, kontrol listesi, fark, form satırları) liste
sayılmadı. Yalnız düzen değişti: API çağrıları, yetki (can*/allowedActions), doğrulama, insan onayı ve emniyet kararı mantığı aynı.

## Dönüştürülen ekranlar
| Ekran / rota | Dosya | Önce | Sonra |
|---|---|---|---|
| Çevrimdışı çakışma merkezi `/app/offline-conflict-center` | ConflictCenterWorkspace.tsx | İki düz tablo (eski :193, :261), satır içi İncele düğmesi | İki EntityGrid (arama, sıralama, CSV; okunan sayfa üzerinde), İncele satır komutu (yalnız açık çakışma, çevrimdışı kapalı), sunucu sayfalaması korunur |
| Rol UAT `/app/role-uat` | UatWorkspace.tsx | Özet düz tablo (eski :152), koşu listesi | Senaryo özeti ve koşular EntityGrid; yüzdesi olmayan senaryo "yürütülmedi" |
| Pilot kapısı `/app/pilot-gate` | PilotGateWorkspace.tsx | Kapı düz tablosu (eski :68) | Kapı ve karar listeleri EntityGrid (durum filtresi); Go/No-Go formu aynı |
| Veri güven merkezi `/app/data-trust-center` | DataTrustCenterWorkspace.tsx | `Rows` düz tablosu (eski :82) | EntityGrid; sunucu önceki/sonraki korunur |
| Excel içe aktarma geçmişi | ImportWorkspace.tsx | Düğme listesi | EntityGrid + Görüntüle; sihirbaz aynı |
| Çevrimdışı politika ayarları `/app/offline-policy-settings` | OfflinePolicySettingsWorkspace.tsx | Geçmiş `<ol>`, modül satırında Görüntüle yok, öneri formu düz | Geçmiş EntityGrid, modül satırında Görüntüle (salt okunur panel), öneri formu RecordForm + sticky RecordFormActions, karar düğmeleri ortak çubukta |
| Kullanıcı yönetimi `/app/user-admin` | UserAdminWorkspace.tsx, user-admin-api.ts | DefinitionGrid, CSV ve sayfa boyutu yok, ayrı önceki/sonraki | EntityGrid sunucu modu: sunucu sayısı, sayfa boyutu 10-100 (`?limit=`), filtreye uyan tüm üyelerin CSV'si (giriş e-postası CSV'ye girmez); davet, yetki, vekâlet formları RecordFormActions |
| Kod listeleri / dinamik alanlar | TenantDefinitionsWorkspace.tsx | Panel düğmeleri dağınık | RecordFormActions (taslak düzenleyicide sticky), yayımla/geri çek ortak çubukta |
| Entegrasyon profilleri `/app/integration-hub` | IntegrationProfileWorkspace.tsx, integration-profiles-api.ts | Teslimatlar düz tablosu (eski :392) | EntityGrid sunucu modu (sayfa boyutu, CSV, yeniden dene); profil formu RecordFormActions |
| Rapor merkezi | ReportCenterWorkspace.tsx | Sonuç düz tablosu (eski :125) | EntityGrid (sıralama, arama; CSV yalnız sunucu `canExport` verdiğinde); gizlenen/bilinmeyen hücre değer gibi görünmez; oluşturucu ve zamanlama formları RecordFormActions |
| Analitik raporlar | AnalyticsReportsWorkspace.tsx | Rapor düz tablosu (eski :146) | EntityGrid (sıralama, arama); tam CSV mevcut izinli sunucu indirmesi |
| Kullanıcı grupları `/app/user-groups` | AccessMatrixWorkspace.tsx | Düzenlenebilir gruplara yol yok | Kimlik yönetimi grup grid'ine bağlantı (yeni metin `AccessMatrixWorkspaceUxf09_copy.editableGroupsHint`, 17 katalog) |
| İK eğitim planı, matris açıkları `/app/training-plan` | HrTalentWorkspace.tsx | Düz tablo + satır düğmesi | EntityGrid (arama, sıralama, CSV), "Plana al" satır komutu |
| Eğitim tipleri | TrainingTypeWorkspace.tsx | Form düğmeleri `vessel-registry__actions` | RecordForm + sticky RecordFormActions; pasife al/etkinleştir onayı ortak çubukta, Vazgeç başta |
| Limanlar, tedarikçiler, iş izni türleri, zorunlu sertifikalar | CompanyListWorkspace.tsx | Kaydet önce, Vazgeç sonra | RecordFormActions (Vazgeç başta, Kaydet sonda) |
| Şirketler | CompaniesWorkspace.tsx | Kaydet önce, Vazgeç sonra | RecordForm columns + sticky RecordFormActions; durum değiştirme ortak çubukta |
| Kimlik yönetimi: gruplar, ünvanlar, sağlayıcılar, politika | identity/admin/GroupsTab, TitlesTab, ProvidersTab, PolicyTab | Elle düğme satırları | RecordFormActions; politika 8 RecordFormSection, "Taslağı kaydet" sticky çubukta, Reddet başta / Onayla sonda (koşullar aynı) |
| Platform yönetimi | identity/PlatformAdminWorkspace.tsx | Elle düğmeler, onay penceresinde Onayla önce | RecordFormSection + RecordFormActions |
| Marka | BrandingWorkspace.tsx | `fieldset.form-grid` | RecordFormSection + RecordFormActions (önizleme yerleşimi korunur) |

## Bilerek bırakılanlar (kayıt içi veya tasarım gereği)
- Pano ve özet ekranları (`CommandDashboardWorkspace` kayıt dışı bölümleri, `ExecutiveDashboardWorkspace`, `SystemHealthWorkspace`, `SetupChecklistWorkspace`, İK pano sayı tabloları): salt okunur özet; kayıt ekranları UX-OPS-GRID ile zaten grid.
- Kayıt içi ayrıntı tabloları: iş izni izolasyon/gaz/SIMOPS satırları, risk yöntem matrisi, düzenleme matrisi ve kapsam tabloları (RegulatoryScreens, RegulatoryReview), emisyon girdileri, römorkör hazırlık kontrolleri, SIRE fark/madde tabloları, veri mutabakatı sayıları, pilot programı hafta kriterleri, ödül rubrik/puan tabloları, İK pozisyon–gemi bağlantıları, entegrasyon koşu içeriği, kod listesi değer satırları, erişim matrisi, öneri/fark tabloları.
- UAT sonuç/bulgu satırları ve PilotGate destek kalemleri: her satırın kendi formu var.
- Açık (UXF-07'den devreden, arka uç gerektirir): özel rol emekliye ayırma (yeni denetlenmiş komut + migration), bildirim yükseltme kuralları (yeni varlık + migration). Bu paket yalnız ön yüz düzenidir.
- Kalan `type="submit"` + RecordFormActions olmayan formlar (tarama listesi: Certificate*, Crew*, Tug*, Vessel*, Daily*, AccountWorkspace, SignInPage vb.): kayıt içi iş akışı panelleri veya oturum sayfaları; bir sonraki dalgada ekran ekran ele alınmalı.

## Doğrulama (23.12.2026, yerel, Node 22.15)
- `npx tsc -b --pretty false` (frontend): exit 0.
- `npx eslint --max-warnings 0 <değişen 42 ts/tsx dosyası>`: exit 0.
- Hedefli: `npx vitest run <değişen 18 test + import eden 3 test + 5 i18n testi>`: 26 dosya, 325/325 geçti.
- Tam ön yüz: `npx vitest run`: 390 dosya, 5575/5575 geçti, exit 0.
- Arka uç değişmedi; .NET/PostgreSQL testleri bu paket için gerekmedi (CI koşar). Tarayıcı/Playwright yolculuğu DEFERRED. Bağımsız QA yapılmadı.
