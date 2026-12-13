# PRODUCT-UX-09 — MD-03 eğitim tipleri kataloğu

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri DEFERRED (Docker yok). Bağımsız QA yapılmadı. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/analysis/product-ux-gap-20261211.md` MD-03 ("eğitim tipleri"; kullanılan kayıt silinmez, pasife alınır).
Commit'ler: 83742205 (API), bcf4d887 (web); alt-ajan a51e4eee. Birleştirme sonrası düzeltme: `code_in_use` denetim kodu kaydedildi. Eksikliği yeni yerel `Fail` taraması buldu; kod kaydedilmeseydi istek 503 dönerdi.

## Teslim edilenler
- **Tablo `core.TrainingTypes`** (migration `20261213021725_TrainingTypes`):
  - Kod kiracı içinde tekildir, büyük harfle saklanır.
  - Kategori kapalı bir listedir: Stcw / Company / Familiarization / Other. Bu, şirketin kendi gruplamasıdır; düzenleyici onay anlamına gelmez.
  - Geçerlilik süresi isteğe bağlıdır (1–240 ay); boş değer "kayıtlı değil" demektir.
  - Durum, gerekçe, revizyon ve xmin alanları vardır.
- **API `/api/v1/training-types`:** liste (q, kategori, durum, sıralama, sayfalama), kayıt, oluşturma, güncelleme, durum değiştirme, silme. Parça kataloğuyla aynı yetki, CSRF, idempotency ve denetim yolunu kullanır; denetim kaydına metin alanları yazılmaz.
- **"Kullanımda" kuralı:** Bir tip, personel yetkinlik matrisindeki TRAINING/FAMILIARIZATION gereksiniminin `Reference` alanında ya da İK eğitim planı kaleminin `RequirementCode` alanında geçiyorsa kullanımda sayılır.
  - Kullanımdaki tip silinemez (409 `resource_in_use`).
  - Kodu değiştirilemez (409 `code_in_use`).
  - Adı değiştirilebilir, pasife alınabilir.
- **Web:** Tanımlamalar › Eğitim tipleri (`/app/training-types`) grid, form ve kayıt sayfası. 17 dil, TR/EN yardım. Menüde artık 71 sayfa var.
- **Demo fikstürü:** üç KURGUSAL tip, yalnız `--demo-fixtures` ile yüklenir. Onaylı bir STCW kataloğu değildir.

## Tasarım kararı ve sınırı
- Mevcut kayıtlar bu tiplere yabancı anahtarla bağlanmadı; serbest metin kodla eşleşiyor. Bu yüzden kullanım kontrolü ile silme arasında yeni bir referans eklenirse silme engellenmez.
- İK planı ve yetkinlik matrisi ekranlarının bu katalogdan seçmesi ayrı bir iştir. O iş yapılırken RESTRICT yabancı anahtar eklenecek.
- Eğitim tipleri SET-01 kurulum kontrol listesine eklenmedi.

## Doğrulama (birleşik dal, gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` + test projeleri | 0 hata |
| Domain (tam) | 2582/2582 |
| Persistence `MigrationIdOrdering`, `TrainingTypeFixture`, `VesselRegistryParticularsFixture`, `ApiSecurityAuditLiteralCode`, `RetiredVesselGuard` | 22/22 (`code_in_use` kaydından önce 1 hata vardı; düzeltildi) |
| API `EndpointProfileRegistry`, `S1AuditedWriteArchitecture`, `WorkspaceMenuLabel`, `CrewSuitabilityGateSetting` | 15/15 |
| `has-pending-model-changes` | değişiklik yok |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated` | OK / OK / OK |
| OpenAPI (944 yol) + `api.d.ts` yeniden üretimi | fark yok |
| `tsc --noEmit` | temiz |
| vitest TrainingType, VesselRegistry, PartCatalog, Crew, menü, SettingsNav, enterprise, help, i18n | 29 dosya, 1270/1270 |
| PG: `TrainingTypeTests` (3), `DemoFixtureCommandPostgresTests`, `S1ScopeCoverageTests` (635/598/623) | AUTHORED, **DEFERRED** |

## Bağımsız QA (HEAD 00475ac8) ve düzeltmeler — commit e80e16b5
QA engelleyici bir sorun bulmadı. Denetim kodlarının hepsi kayıtlı. Kiracı izolasyonu ve yetki modeli parça kataloğuyla aynı. Veritabanı kısıtları domain kurallarıyla uyumlu. QA'nın koştuğu testler: Domain 3/3, Persistence 7/7, vitest 29/29.

| # | Bulgu | Karar |
|---|---|---|
| 1 | Matris boşluğundan oluşan İK plan kalemleri `RequirementCode` alanında gereksinim türü kelimesini taşıyor ("TRAINING" vb.). Kodu TRAINING olan bir tip yanlışlıkla kullanımda görünüyordu | **Düzeltildi.** Tür kelimeleri İK planı tarafında hiçbir tipi kullanımda saymaz. Gerçek referans zaten matris satırından kontrol ediliyor |
| 2 | Kullanım kontrolü yazma işleminden önce koşuyor (yarış) | **Kabul edildi**, kodda belgelendi. Planlanan RESTRICT yabancı anahtarla kapanacak |
| 3 | Liste her satır için iki sorgu atıyordu | **Düzeltildi.** Sayfa başına kaynak tablo başına tek sorgu |
| 4 | Pasife alma gerekçesi çok satırlı bir kutu, ama satır sonu reddediliyordu | **Düzeltildi.** Satır sonu ve sekme kabul ediliyor, diğer kontrol karakterleri reddediliyor. Parça kataloğunda aynı sorun var, açık kalan iş olarak kayıtlı |
| 5 | `problem.codes.code_in_use` dil dosyalarında yoktu | **Düzeltildi**, 17 dile eklendi |
| 6 | Kullanımdaki tipin kodu formda düzenlenebiliyordu | **Düzeltildi.** Kod salt okunur, gerekçesi gösteriliyor |
| 7 | Gridde pasif tip için düğme gerekçesi yalnız "Pasif" yazıyor | Açık (düşük) |
| 8 | Silme 409 aldıktan sonra liste yenilenmiyordu | **Düzeltildi** |
| 9 | Bilgi notu (`btrim` yalnız boşluk kırpıyor) | Değişiklik yok |

Doğrulama (gerçek): build 0 hata; Domain `TrainingTypePolicyTests` 3/3; API `EndpointProfileRegistry` ve `S1AuditedWriteArchitecture` 7/7; `test_i18n_untranslated` OK; tsc ve eslint temiz; vitest TrainingType, i18n ve request-problem 94/94 (6/6 dahil, güncellenen test ile).

## MD-03 kalan iş — katalogdan seçim ve RESTRICT yabancı anahtar (13.12.2026)
Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri DEFERRED (Docker yok). Bağımsız QA yapılmadı.
- **Şema** (migration `20261213190641_TrainingTypeReferences`, tek migration): `crew.CompetenceRequirements.TrainingTypeId` ve `hr.TrainingPlanItems.TrainingTypeId` (nullable). Kiracı bileşik FK `(TenantId, TrainingTypeId) → core.TrainingTypes(TenantId, Id)`, ON DELETE RESTRICT (MD-02 gemi sınıflandırma kalıbı). Matriste yalnız TRAINING/FAMILIARIZATION gereksinimi tip taşıyabilir (`CK_CrewCompetenceRequirement_TrainingType`).
- **Sunucu kuralı:** Yeni seçim kiracının **aktif** tipi olmalı. Pasif tip yeni seçimde 409 `training_type_inactive` (SecurityEventCodes'a kayıtlı, 17 dil). Kaydın zaten taşıdığı pasif tip düzenlemede korunur. Başka kiracının tipi bulunmaz (400, varlık sızdırmaz). Tip seçilince kod metni tipin kodudur; farklı metin 400. Kullanımdaki tipin silinmesi önce kontrolle, yarışta FK ile 409 `resource_in_use`.
- **Geçiş (backfill):** `TrainingTypeLinkBackfill`, DbMigrator her çalıştığında, denetimli SaveChanges ile (sistem aktörü `system:training-type-link-backfill`) bağlanmamış satırları aynı kiracıda **tam kod eşleşmesiyle** bağlar. Eşleşmeyen satır bağlanmaz, "İnceleme gerekli" görünür; katalog kaydı uydurulmaz. İdempotent; revizyon değişmez. Kapalı plan kalemine yalnız bu bağlama izinlidir.
- **Uyumluluk:** API serbest metni hâlâ kabul eder (eski istemciler). Bu satırlar `ReviewRequired` durumunda gösterilir. Ekranlar yalnız katalogdan seçer. Yeni matris eğitim satırı tip seçmeden kaydedilemez.
- **Web:** Ortak `TrainingTypeSelect` (tüm sayfalar, kod sırası, yükleniyor/boş/hata+yeniden dene, pasif tip "(Pasif)"). İK eğitim planı ve yetkinlik matrisi formları bu seçimi kullanır.

| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata, 0 uyarı |
| Domain `TrainingTypePolicyTests` | 6/6 |
| Persistence `TrainingTypeFixture`, `MigrationIdOrdering`, `ApiSecurityAuditLiteralCode`, `FleetClassificationFixture` | 20/20 |
| API `EndpointProfileRegistry`, `S1AuditedWriteArchitecture`, `SerializableTransactionGuard` | 9/9 |
| `has-pending-model-changes` | değişiklik yok |
| OpenAPI + `api.d.ts` yeniden üretimi | yalnız yeni alanlar |
| tsc, eslint (değişen dosyalar) | temiz |
| vitest TrainingTypeSelect, HrTalent, CrewCompliance, TrainingTypeWorkspace, i18n | 115/115 |
| PG `TrainingTypeReferenceTests` (3) | AUTHORED, **DEFERRED** |

### MD-03 kalan iş — bağımsız QA (13.12.2026, alt-ajan, salt okuma) ve düzeltmeler
Blocker yok, 1 major, 7 minor.
1. **Major — düzeltildi.** Sertifika, sağlık, onay ve yetkinlik boşluğundan açılan plan kalemleri yanlışlıkla "İnceleme gerekli" görünüyor ve eğitim tipi seçilebiliyordu.
   - Durum artık gereksinim tipine göre hesaplanıyor (`PlanLinkState(code, type, requirementType)`). Bu kalemler `None` görünüyor.
   - Sunucu bu kalemde tip seçimini 400 `not_training_requirement` ile reddediyor.
   - Backfill bu kalemleri ne bağlıyor ne sayıyor.
   - Arayüz bu kalemlerde tip seçiciyi göstermiyor.
2. **Düzeltildi.** Backfill `DbUpdateException` alırsa DbMigrator düşmüyor. Bağlama işlemi tümüyle geri alınıyor, satırlar "İnceleme gerekli" kalıyor ve bir sonraki çalıştırma yeniden deniyor.
3. **Düzeltildi.** Kapalı kaleme yalnız bağ eklenmesine izin veren istisna artık sadece yönetici içe aktarma bağlamında (sistem aktörü) geçerli. Birim testi güncellendi.
4. **Düzeltildi.** Boşluk kalemine miras kalan tip, kodu tipin kodu yapıyor. Farklı bir metin gelirse 400 `training_type_code_mismatch` dönüyor. Pasif tipin mirası bilerek izinli: boşluk o gereksinimi adlandırıyor, yeni bir seçim değil.
5. **Düzeltildi (14.12).** `trainingTypeId` gönderilmeyen düzenleme, gönderilen kod metni hâlâ bağlı tipin koduysa (büyük/küçük harf duyarsız, boş değil) bağı korur; farklı veya boş metin bilinçli serbest metne geçiştir, bağ kalkar (`TrainingTypePolicy.RetainedLink`; matris ve eğitim planı düzenlemesi). Domain 7/7; PG `Matrix_edit_from_a_client_that_sends_no_type…` AUTHORED, DEFERRED.
6. **Açık.** Tip kodu değişirken veya pasife alınırken eşzamanlı bağlama yarışı var. Kilit ham SQL (`FOR SHARE`) gerektirir; MD-02'deki B4 kararı gibi kabul edilen yarış olarak duruyor.
7. **Düzeltildi.** Katalogsuz kiracıların plan kalemleri de sayılıyor.
8. **Açık.** PG test boşlukları: plan kalemi backfill'i, katalogsuz kiracı, silme yarışında 23503, `typeGone` eşlemesi.

Doğrulama: build 0/0; Domain `TrainingTypePolicyTests` 6/6; Persistence `TrainingTypeFixtureTests` 5/5; API Integration dışı 819/819; Persistence Integration dışı 351/351; tsc 0; eslint 0; vitest HrTalent, TrainingTypeSelect ve CrewCompliance 28/28. PG testleri DEFERRED.
