# UXF-10 — İş akışı panel formları, kalan gridler, nozzle form deseni, rol emekliye ayırma, bildirim yükseltme kuralları

Durum: AUTHORED_LOCALLY_VERIFIED + bağımsız QA düzeltmeleri (UX geri bildirim paketinin yerelde doğrulanmış alt paketi; canonical sprint veya sürüm kapısı değildir).
Dal: `feature/uxf-10-forms-20261223` (taban `origin/integration/po-uat2-20261207` @ 82e2228c).
Kaynak: kullanıcı 23.12.2026 ("ekranlarda hâlâ grid ve buton düzeni olmayan yerler var"), `docs/phases/UXF-09-GRID-FINISH.md` "Bilerek bırakılanlar",
`docs/phases/UXF-07.md` "Not done" (survey rank 6 ve 8), `docs/claude-handoff-nozzle-parity.md` son bölüm (useFormAttempt açığı).

## Teslim edilen davranış
- **İş akışı panel formları** (RecordFormActions: Vazgeç başta, Taslağı kaydet ortada, ana eylem sonda; useFormAttempt: Kaydet hep açık, basınca eksikler FormErrorSummary'de, istek gitmez):
  CertificateAssertionPanel, CertificateExtractionReview, CertificatePanel, CertificateRenewalOfflinePanel (useLeaveGuard), CertificateRenewalWorkflowPanel,
  VesselDocuments, VesselFiles, VesselIdentityHistorySection; CrewAppraisalsWorkspace, CrewDutyViews, CrewPersonalProfile, CrewWorkspace, TugJobLifecycle,
  TugReadinessWorkspace, TugWeatherWorkspace, TugOfflinePanel, TugPlanningPanel, TugRecordPanel, TugOperationsWorkspace. `record-form.tsx` Choice/DateInput/TextInput
  dışarıdan id ve hata özelliği alır (yalnız ekleme).
- **Bilerek bırakılanlar:** WorkspaceVesselSwitcher (diyalog içi arama), CrewEnterpriseRoster ve TugBoardView (filtre çubukları), CrewPersonalFiles (yükleme panelini açan seçici),
  submit'i olmayan iki düğmeli kabul/ret formları. Üst bileşeni onDirty ile koruyan panellere ikinci leave guard eklenmedi (çift soru olmasın).
- **Ortak grid:** CrewSelfServiceWorkspace (Profilim alt listeleri salt okunur grid; belgeler ve düzeltme talepleri Yeni/Görüntüle/sunucu izinli eylemler; inceleme kuyrukları),
  RiskStartersWorkspace (şablon grid'i, Görüntüle, yetkiye bağlı "Taslak olarak kopyala"), ConfidentialReportingWorkspace (yalnız gemi seçim listesi grid oldu; bildirim listesi bu sayfada yok).
  Hiçbirinde CSV yok; gizli bildirim kuralları (kim ne görür) değişmedi; kişi adı yalnız sunucunun nameState kuralıyla.
- **Nozzle formları:** yeni ortak `checked-form.tsx` (CheckedForm) — Kaydet hep açık, zorunlu alan eksikleri gönderimde gösterilir, sunucu alan hataları korunur. Satın alma
  (talep, teklif, sipariş, limit), tedarikçi ve portal bağlantıları, stok, finans (bütçe, fatura, ayarlar), bordro, emisyon, ekip planlama tarih formu, kalkış hazırlığı pencere formu,
  ReadinessChangePanel ve ShipRecordsPanel formları. İstisna: stok hareketi Kaydet'i bakiye okunurken kapalı (okunan sıra numarası gerekir). Kalkış emniyet kararı formu, ikinci kişi ve
  insan onayı mantığı değişmedi; POL-DEFAULT-01 eksik taslak kaydı korunur.
- **Özel rol emekliye ayırma** (`POST` TenantRoleRetire, `role.publish` gerekir): sistem/sentetik/zaten emekli/açık taslaklı rol reddedilir; atama veya grup bağı varsa 409 `role_in_use`
  (sayılarla), hiçbir bağ kendiliğinden kaldırılmaz. Emekli rol yetki vermez, yeniden atanamaz, gruba bağlanamaz, yeni sürüm açılamaz. SERIALIZABLE, sürüm kontrolü, denetim kaydı.
  Ön yüz: rol gridinde "Emekliye ayır" (gerekçe + onay, nedenli devre dışı).
- **Bildirim yükseltme kuralları** (`NotificationEscalationRule`; List/Options/Get/Create/Update/Delete): kiracı filtresi, CSRF, Idempotency-Key, sürüm kontrolü, hedef doğrulama
  (sistem rolü, yayınlanmış emekli olmayan rol veya aktif kişi; kişi id ile doğrulanır). Yönetim yetkisi olmayan okuyucu kişi hedefinin adını/id'sini görmez; kişi sütunu CSV'ye çıkmaz.
  Sentetik seed: kiracı başına 2 pasif FICTIONAL kural. Ekran: Ayarlar › Tanımlar › Bildirim yükseltme kuralları (`/app/notification-escalation`), ortak grid + RecordForm.
  **Güncelleme (FINAL-CLEANUP-20261223):** motor artık bakım ailesi kurallarını okur; ayrıntı `docs/phases/FINAL-CLEANUP-20261223.md`. Eski sınır metni:
  **Sınır:** bildirim motoru bu kuralları OKUMAZ (yanıtlarda `engineReadsRules=false`, sayfa bunu yazar); otomatik yükseltme işletmecinin onaylı `Notifications:Rules`
  yapılandırmasından sürer. Motor bağı ayrı, insan onaylı bir iş olmalı.
- Migration `20261223092849_Uxf10RoleRetireAndEscalationRules`; S1 777/731/766 (+4 kritik); endpoint-profile, OpenAPI, `generate:api` güncel.
- i18n (17 dil): `Uxf10BeRoleRetire`, `Uxf10BeEscalationRules`, `Uxf10CSelfService`, `Uxf10CRiskStarters`, menü etiketi.

## Bağımsız QA (e7d4d95a) ve düzeltmeler
Karar ACCEPT_WITH_FIXES, blocker/major yok; 7 minor düzeltildi: kişi hedefi 1000 sınırı (id ile doğrulama), minSeverity önem sırasıyla sıralama, okuyucuya kişi adı/CSV sızıntısı,
emekliye ayırma için role.publish, eksik API testleri (yalnız taslak yetkisi 403, grup bağı 409, emekli rol gruba bağlanamaz, emekli rol yetki vermez, audit ActorId),
self-servis ham durum kodları + eksik Vazgeç, Tanımlar menü girişi. Açık kalan: atama durumları şirketin yapılandırdığı adlardır; "Draft" dışındakiler "Beyan edilen durum: {ad}" olarak görünür.

## CI 51316434525 (e7d4d95a) teşhisi
- api-gate-part (1): `S1ScopeCoverageTests.cs:149` — sabit S1 sayaçları 773/727/762 kaldı; yeni 4 kritik uç için 777/731/766'ya güncellendi.
- api-gate-part (2): `PersonCredentialVerifierApiTests.cs:55` — `[passes, lapses]` sırası `Order()` edilmiş rastgele Guid listesiyle karşılaştırılıyordu (bu paketten bağımsız, %50 kırılgan);
  iki taraf da sıralanarak küme karşılaştırmasına çevrildi. Doğrulama gevşetilmedi.
- frontend-and-browser ve api-gate-part (0) yeşil.

## Doğrulama (23.12.2026, yerel)
- `npx tsc -b --pretty false`: exit 0. `npx eslint --max-warnings 0` değişen 70 ts/tsx: exit 0.
- Tam vitest (paralel ajan yükü altında): 409 dosya, 5777/5788; 11 başarısızlık zaman aşımı ve 2 worker çökmesi, hepsi bu paketin değiştirmediği dosyalarda; CI frontend işi aynı commit'te yeşil.
- Hedefli vitest: QA 29 dosya 283/283; QA düzeltmeleri 128/129 (code-option-labels 5 sn zaman aşımı; 60 sn sınırla 8/8).
- .NET: Domain `Requirement=UXF-10` 25/25; API (gerçek PG) `Requirement=UXF-10` 3/3, `S1ScopeCoverageTests.Current_mutation_routes...` 1/1, `A_verified_person_document...` 1/1;
  pre_pilot/critical write/endpoint profile unittest 86 OK.
- Playwright DEFERRED.
