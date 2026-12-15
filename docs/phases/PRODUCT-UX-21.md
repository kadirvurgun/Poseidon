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

## Bağımsız QA (14.12, alt-ajan, salt okuma) ve düzeltmeler (f4723020)
Blocker yok, 1 major, 8 minor.
- **M1 düzeltildi.** Bağlı tipin adı değişince form eski metni aynı id ile gönderiyor ve kayıt 400 alıyordu. Artık kaydın saklı metni (`EquipmentTypePolicy.IsStoredText`) bağlı tipi adlandırmış sayılır, metin güncel ada yenilenir; id'siz içe aktarmada da bağ korunur. Domain testi + PG vakası (DEFERRED).
- **Minor 1 düzeltildi.** Seçimi temizlemek bağsız kaydın özgün serbest metnini geri yükler (UNKNOWN kanıtı kaybolmaz).
- **Minor 3 düzeltildi.** DbMigrator eğitim ve ekipman tipi backfill'leri her veritabanı hatasını (`PostgresFailure.IsDatabase`) ve guard reddini yakalar; migrator düşmez.
- **Minor 4 düzeltildi.** "Kullanımda" kuralı backfill ile aynı: tam (ordinal) kod veya ad eşleşmesi.
- Açık: #2 pasife alma/seçim yarışı (kabul edilen yarış; yorum READ COMMITTED gerçeğini söylemiyor), #5 backfill pasif tipe de bağlar (bilinçli: göç, yeni seçim değil), #6 `AssetRevision.Snapshot` tip bağını tutmuyor (denetim izinde var), #7 SET-01 v2 adım listesi yayımlanmamış paket içinde iki kez değişti (UAT'a çıkmadı, sürüm v2 kaldı).
- Doğrulama: Domain `EquipmentTypePolicyTests` 7/7, API `EquipmentTypeContractTests` + S1 mimari 6/6, vitest TechnicalWorkspace 34/34.

## Ek (14.12 06:00): parça kataloğu ↔ ekipman tipi bağı (alt-ajan d3481285, birleştirme ac09a589)
- `PartCatalogItems.EquipmentTypeId` kiracı bileşik RESTRICT FK, migration `20261214023736_PartCatalogEquipmentType`; tip metni sınırı 200 (tip adı sınırıyla aynı).
- Ortak `EquipmentTypePolicy.ResolveLink` (ekipman ve parça aynı kural: aktif seçim, pasif 409, korunan bağ, yeniden adlandırma sonrası saklı metin, id'siz istemcide bağ yalnız metin hâlâ tipi adlandırıyorsa; metinden yeni bağ kurulmaz).
- "Kullanımda"/silme 409 parça bağlarını ve eşleşen bağsız parça metinlerini sayar; `EquipmentTypeLinkBackfill` parçaları da bağlar (revizyon değişmez).
- Web: parça formunda `EquipmentTypeSelect`, grid'de "İnceleme gerekli" rozeti; 17 dil, TR/EN yardım.
- Alt-ajan doğrulaması: build 0/0, pending yok, Domain 2820/2820, Persistence 357/357, API 828/828 (Integration dışı), script testleri 50 OK, tsc 0, vitest 14 dosya 1187/1187 (iki koşu). PG 2 test DEFERRED.
- Bağımsız QA (14.12 06:20): blocker/major yok. Açık minor: backfill her DbMigrator koşusunda id'siz yazılmış yeni metinleri de bağlar (pasif tipe de; ekipmandaki kabul edilen tasarımla aynı — "metinden yeni bağ kurulmaz" yalnız API için geçerli); parça kaydında bağ çözümü işlem dışında (pasife alma yarışı, kabul edilen yarış sınıfı); Down migration'ı 200→120 daraltması uzun tip adlı veriyle 22001 verebilir. TechnicalEndpoints refactor'ı davranış eşdeğer bulundu.

## 14.12 07:50 eki
- Down daraltması düzeltildi (2403e3b0): `20261214023736_PartCatalogEquipmentType` geri dönüşte `EquipmentType` sütununu 120'ye daraltmaz; 121–200 karakterlik ad 22001 vermez. Persistence Release build 0 hata. PG geri-ileri testi DEFERRED (Docker yok).
