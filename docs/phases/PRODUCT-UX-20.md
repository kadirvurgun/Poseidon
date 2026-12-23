# PRODUCT-UX-20 — RAD-006 IMO temelli gemi kimlik geçmişi

Durum: **AUTHORED_UNVERIFIED**. Yerel hedefli testler geçti. PostgreSQL entegrasyon testleri yazıldı ama koşulmadı (**DEFERRED**, Docker yok). Push yok.
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-006 (P1, ADAY); PO belgesi L47–L50 ("Gemi adı, bayrak, sahiplik ve işletmeci değişiklikleri geçmişe dönük saklanabilir. Yetkili harici veri kaynaklarıyla entegrasyon…").
Dal: `feature/product-ux-20261211`. Commit'ler: `546c27ea` (özellik), `aced68c7` (S1 sayaçları), yardım, QA düzeltmeleri, `136ed7aa` (migration `20261213193634_VesselIdentityHistory` + OpenAPI/api.d.ts).

## Teslim edilenler
- **Domain** `VesselIdentityHistoryPolicy`:
  - Kapalı alan listesi: gemi adı, bayrak (ISO 3166-1 alfa-2), kayıtlı malik, işletmeci, MMSI (9 hane), çağrı işareti.
  - Geçerlilik başlangıcı zorunlu; 1850 ile bugün arasında olmalı.
  - Düzeltme kaydı gerekçe ister.
  - Güncel değer projeksiyonu: alan başına en son geçerli ve düzeltilmemiş kayıt. Eşitlikte en son kaydedilen seçilir.
- **Kalıcılık** `VesselIdentityEntries`:
  - Kayıtlar yalnız eklenir. Güncelleme veya silme SaveChanges korumasında `InvalidOperationException` verir.
  - Düzeltme, aynı kiracı/gemi/alandaki kayda kompozit FK ile bağlanır. Başka gemi veya kiracıya bağlanamaz.
  - Bir kayıt yalnız bir kez düzeltilir (filtreli tekil indeks).
  - Gemiye FK `RESTRICT`. Kiracı sorgu filtresi var.
  - Denetim kaydı yalnız alan adını ve düzeltme işaretini tutar; değer, kaynak ve not `ValuesWithheld`.
- **API**:
  - `GET /api/v1/vessels/{id}/identity-history`: gemi kapsamlı okuma; sayfa 1–100.
  - `POST` aynı yol: gemi düzenleme yetkisi (PUT /vessels ile aynı exact action ve commit öncesi yeniden kontrol), CSRF, Idempotency-Key makbuzu.
  - Hata kodları: 400 `validation_failed` (alan kodlarıyla), 409 `identity_entry_superseded` / `identity_entry_mismatch` / `idempotency_key_reused`.
  - Pasif gemide de kayıt açılabilir: satılan geminin geçmişi tutulur.
  - Yanıt her zaman `Provenance=Declared` ve `Screening=NotConfigured` döner.
  - Sözleşmeler güncellendi: endpoint-profiles (+2), S1 kapsamı (+1 kritik, sayaçlar), denetim sözlüğü.
- **Arayüz** (Tanımlamalar › Gemiler ve römorkörler › kayıt):
  - "Kimlik geçmişi" bölümünde güncel değerler, tarihçe tablosu (düzeltilen kayıt üstü çizili, "Düzeltildi" etiketli), ekleme formu ve gerekçeli düzeltme formu bulunur.
  - Yükleniyor, boş, hata/tekrar dene ve salt okuma durumları var.
  - "Yaptırım taraması yapılandırılmadı" notu her zaman görünür.
  - 17 dil. Yardım rehberinde TR/EN birer cümle.

## Kararlar ve varsayımlar
- **Yaptırım taraması yok.** PO belgesi yalnız "yetkili harici veri kaynaklarıyla entegrasyon" diyor; bir sağlayıcı seçilmedi. Hiçbir sonuç üretilmez veya ima edilmez. Sağlayıcı seçimi müşteri ayarıdır ve açık karardır.
- **Kimlik geçmişi gemi tanımını değiştirmez.** Ad değişikliği kaydı, tanımdaki `Name` alanını güncellemez; ikisi ayrı tutulur. Otomatik eşitleme, beyanın ana veriyi sessizce değiştirmesi olurdu.
- **IMO numarası geçmiş alanı değildir.** IMO numarası gemi ömrü boyunca sabittir (SOLAS XI-1/3); tanımdaki MD-01 alanında kalır.

## Doğrulama (gerçekten koşulanlar)
| Komut | Sonuç |
|---|---|
| `dotnet build backend/Poseidon.Api` | 0 uyarı, 0 hata |
| `dotnet test tests/Poseidon.Domain.Tests --filter VesselIdentityHistoryPolicyTests` | 14/14 |
| `dotnet test tests/Poseidon.Api.Tests --filter "Category!=Integration"` | 819/819 |
| `npx vitest run VesselIdentityHistorySection.test.tsx VesselRegistryWorkspace.test.tsx` | 22/22 |
| `npx vitest run src/help/help-coverage.test.ts src/help/user-manual.test.ts` / `HelpPanel` + `HelpCenterWorkspace` | 1001/1001, 31/31 |
| `npx tsc -b --noEmit`, eslint (değişen dosyalar) | 0 hata |
| `py scripts/test_endpoint_profiles.py`, `test_s1_audit_contract.py`, `test_i18n_untranslated.py`, `i18n_untranslated.py` | OK; 0 eksik anahtar |

## Bağımsız QA (13.12.2026, alt-ajan, salt okuma)
Blocker yok. Güvenlik, kiracı izolasyonu, yalnız-ekleme, idempotency ve audit tarafı doğrulandı.
1. **Major — OpenAPI ve `api.d.ts` üretilmemişti:** düzeltildi (136ed7aa; 960 yol, yalnız ekleme).
2. **Toplam ve güncel değer 2000 kayıtta kesiliyordu:** düzeltildi. Toplam gerçek sayı. Güncel değer ve düzeltme bağı yalnız anahtar sütunlu tam kümeden hesaplanıyor.
3. **Güncel değerler ilk sayfadan türetiliyordu:** düzeltildi. DTO'ya ayrı `current` dizisi eklendi.
4. **Kaydetme hatası "yüklenemedi" diye görünüyordu:** düzeltildi.
   - Ayrı kaydetme hatası metni ve çevrimdışı metni eklendi.
   - `identity_entry_superseded` sonrası liste otomatik yenileniyor.
   - Oturum yokken açıklama gösteriliyor.
5. **Ortak `onDirty` başka bölümün çıkış uyarısını siliyordu:** düzeltildi. Kimlik bölümüne ayrı bir parça verildi.
6. **UTC/yerel "bugün" farkı:** düzeltildi.
   - İstemci yerel tarihi kullanıyor.
   - Sunucu "bugün"ü UTC+14 ile hesaplıyor, yani hiçbir yerel bugün reddedilmiyor.
7. **Açık bırakıldı:**
   - Sentetik seed fixture yok: kimlik geçmişi beyan verisidir ve demo için gerekli değil.
   - Malik/işletmeci adı kişi adı olabilir; yalnız-ekleme tabloda silme/saklama politikası açık karardır (KVKK/GDPR).
   - Bayrak yalnız iki büyük harf olarak doğrulanıyor; ISO listesiyle karşılaştırılmıyor.

## Birleşik doğrulama (b081548e + 136ed7aa, MD-03 ve F3 dahil)
| Komut | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx` | 0 uyarı, 0 hata |
| `has-pending-model-changes` | "No changes have been made to the model since the last migration." |
| Domain / Persistence / API (Integration dışı) | 2774/2774, 351/351, 819/819 |
| `export_openapi.py` + `generate:api` | 960 yol, 1874 şema; yalnız ekleme |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated`, `test_bundle_offline_acceptance_fixture` | OK |
| `i18n_untranslated.py` | 15 dilde 0 eksik |
| `tsc -b --noEmit` | 0 |
| vitest: kimlik geçmişi, gemi kaydı, iş emri çevrimdışı, TrainingTypeSelect, HrTalent, CrewCompliance, TrainingType, i18n, code-label | 12 dosya; ilk koşuda 2 zaman aşımı (gerçek WebCrypto, 1 sn bekleme). Bekleme 5 sn yapıldı; tek başına 23/23 (3 koşu). |

Not: `CrewPrivacyRegressionTests`, MD-03'ün `TrainingTypeRefDto.Name` alanını (katalog adı) kişisel alan sanıyordu. Testte açık istisna eklendi.

## DEFERRED / açık
- `VesselIdentityHistoryTests` (2 PG testi): yazıldı, koşmadı.
- Yaptırım taraması sağlayıcısı ve kimlik verisi saklama politikası: açık müşteri/PO kararı.
