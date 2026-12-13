# PRODUCT-UX-20 — RAD-006 IMO temelli gemi kimlik geçmişi

Durum: **AUTHORED_UNVERIFIED**. Yerel hedefli testler geçti. PostgreSQL entegrasyon testleri yazıldı ama koşulmadı (**DEFERRED**, Docker yok). Push yok.
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-006 (P1, ADAY); PO belgesi L47–L50 ("Gemi adı, bayrak, sahiplik ve işletmeci değişiklikleri geçmişe dönük saklanabilir. Yetkili harici veri kaynaklarıyla entegrasyon…").
Dal: `feature/product-ux-20261211`. Commit: `546c27ea` (+ S1 sayaçları, yardım, migration ve QA düzeltmeleri aşağıda).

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

## DEFERRED / açık
- `VesselIdentityHistoryTests` (2 PG testi): yazıldı, koşmadı.
