# PRODUCT-UX-21: MD-03 ekipman tipi kataloğu, SET-01 v2 ve MD-03 QA #5 (14.12.2026)

Durum: **AUTHORED + yerel hedefli doğrulama**. PG entegrasyon testleri DEFERRED (Docker yok). Bağımsız QA yapılmadı. Push yok (kimlik dalı CI kırmızı, aşağıda).

## Teslim
- **Ekipman tipi kataloğu** (alt-ajan, af894398 backend + migration `20261213235729_EquipmentTypes`, 32d4e69b web; birleştirme bu dalda):
  - `core.EquipmentTypes` (kiracı, kod tekil ve değişmez, Active/Inactive + gerekçe, xmin); `technical.Assets.EquipmentTypeId` kiracı bileşik RESTRICT FK.
  - `/api/v1/equipment-types` liste/kayıt/oluştur/güncelle/durum/sil; kullanımdaki tip 409 `resource_in_use`; pasif tip yeni seçimde 409 `equipment_type_inactive`; mevcut pasif bağ korunur.
  - `EquipmentTypeLinkBackfill` (DbMigrator, denetimli, `system:equipment-type-link-backfill`): yalnız aynı kiracıda tam kod veya tek tipe ait tam ad eşleşmesi; eşleşmeyen "İnceleme gerekli" kalır, katalog uydurulmaz.
  - Web: Tanımlamalar › Ekipman tipleri grid; ekipman formunda `EquipmentTypeSelect`; bağsız metin "İnceleme gerekli". 17 dil, TR/EN yardım. Sentetik `EquipmentTypeFixtures` yalnız `--demo-fixtures`.
- **SET-01 v2** (5c662058 + bu commit): `setup-checklist.v2`, 15 adım; eğitim tipleri (pozisyonlardan sonra) ve ekipman tipleri (ekipmandan önce) aktif kayıt sayar; v1 yükü istemcide reddedilir.
- **MD-03 QA #5** (3ad80818): `trainingTypeId` göndermeyen düzenleme, kod metni hâlâ bağlı tipin koduysa bağı korur (`TrainingTypePolicy.RetainedLink`); matris ve eğitim planı.
- **MD-01 test boşluğu** (36b956a5): başka kiracının gemi kimliğiyle durum/sınıflandırma 404 ve değişiklik yok (PG, DEFERRED).

## Doğrulama (gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` (birleşik) | 0 hata, 0 uyarı |
| Domain tam (birleşik) | 2781/2781 |
| Alt-ajan: Persistence Integration dışı / API Integration dışı | 355/355 / 822/822 |
| Alt-ajan: `has-pending-model-changes` | değişiklik yok |
| OpenAPI yeniden üretim (birleşik) | 963 yol; yalnız SET-01 açıklaması değişti |
| tsc (birleşik) | 0 |
| vitest SetupChecklist, EquipmentType*, menu-v2, i18n (birleşik) | 9 dosya 106/106 |
| Alt-ajan vitest (EquipmentType, TrainingType, Technical, menü, nav, i18n, help, App…) | 36 dosya 1919/1919 |
| `test_i18n_untranslated.py`, endpoint profilleri, S1 denetim sözleşmesi | OK |
| PG: `EquipmentTypeTests` (4), `SetupChecklistTests`, `TrainingTypeReferenceTests` yeni vaka, `VesselRegistryTests` yeni vaka, `S1ScopeCoverageTests` | AUTHORED, **DEFERRED** |

## Açık
- Parça kataloğu `PartCatalogItems.EquipmentType` hâlâ serbest metin.
- Tip pasife alma ile eşzamanlı bağlama yarışı (eğitim tipleriyle aynı kabul edilen yarış).
- Kimlik dalı 9138dca1 CI kırmızı (`test_pre_pilot_security_gate` 27 kimlik rotası, `test_regression_inventory` `/invitations/accept`) — bu dalda da yerelde aynı; bu dala ait değil.
