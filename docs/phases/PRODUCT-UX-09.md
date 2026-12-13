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
