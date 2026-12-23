# PRODUCT-UX-08 — MD-01 gemi kimlik ve temel özellikleri

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri ve migration'ın gerçek PG'de uygulanması DEFERRED (Docker yok). Bağımsız QA bekliyor. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/analysis/product-ux-gap-20261211.md` MD-01 kapsam açığı (QA 13.12).
Commit'ler: 458397a2 (backend), 9d14c705 (web); alt-ajan a6b3ba44, dalda birleştirildi.

## Teslim edilenler
- **`Vessel` alanları:** IMO numarası, MMSI, çağrı işareti, GT, NT, DWT, inşa yılı, bağlama limanı, çekme gücü (t, yalnız römorkör). Hepsi isteğe bağlı; eksik değer boş kalır, 0'a çevrilmez.
- **Migration `20261213013309_VesselRegistryParticulars`:** kiracı içinde tekil IMO (filtreli tekil indeks) ve format/aralık CHECK kısıtları.
- **Domain `VesselRegistryParticularsPolicy`:**
  - IMO kontrol basamağı: 7..2 ağırlıklı toplam, mod 10.
  - MMSI 9 hane.
  - Çağrı işareti biçimi.
  - Tonajlar > 0, NT ≤ GT.
  - İnşa yılı aralığı.
  - Çekme gücü yalnız römorkör için.
- **API `POST /api/v1/vessels/{id}/registry-particulars`:**
  - Gemi düzenleme ile aynı exact-action kapısı, commit öncesi yeniden kontrol, CSRF, idempotency ve `expectedVersion`.
  - 400 alan kodları, 409 `duplicate_imo`.
  - Denetim kaydı yalnız hangi alanların değiştiğini yazar, değerleri yazmaz.
- **Liste:** IMO/MMSI/çağrı işareti sütunları, arama ve sıralama (bilinmeyen değerler sonda).
- **Web:** kayıt görünümü, `/edit` formu (istemci kuralları domain ile aynı). 17 dil, TR/EN yardım.
- **Demo fikstürü:** kurgusal IMO 1000xxx (geçerli kontrol basamağı), MID 200 MMSI, `FIC000n` çağrı işaretleri. Yalnız `--demo-fixtures` ile çalışır.

## Tasarım kararı
- Yeni alanlar geminin kendi tanım verisidir.
- Uygulanabilirlik kararı hâlâ mevzuat profilindeki (`RegulatoryDraftContent`) IMO ve diğer alanları kullanır.
- Römorkör planlaması hâlâ `TugProfile` çekme gücünü kullanır.
- Sicil IMO'su ile profil IMO'su farklıysa kayıt sayfası uyarı gösterir; otomatik eşitleme yapılmaz.
- Mevcut profil IMO'ları yeni kolona kopyalanmadı. Bu kopyalama denetim yolunu atlayan ham SQL gerektirirdi.

## Doğrulama (birleşik dal: RAD-004 QA düzeltmeleri 3ff9416c + MD-01, gerçek sonuçlar)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` | 0 hata |
| Domain (tam) | 2575/2575 |
| Persistence `MigrationIdOrdering`, `VesselRegistryParticularsFixture`, `RetiredVesselGuard`, `ApiSecurityAuditLiteralCode` | 19/19 |
| API `EndpointProfileRegistry`, `S1AuditedWriteArchitecture`, `CrewSuitabilityGateSetting`, `WorkspaceMenuLabel` | 15/15 |
| `has-pending-model-changes` | değişiklik yok |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated` | OK / OK / OK |
| `test_uat_deploy` | 47/47 OK |
| OpenAPI (941 yol) + `api.d.ts` yeniden üretimi | fark yok |
| `tsc --noEmit` | temiz |
| vitest Crew/VesselRegistry/Classification/Companies/audit/Regulatory/qualification/VesselRetired/VoiceEventDraft/help/i18n | 47 dosya, 1594/1594 |
| PG: `VesselRegistryParticularsTests`, `S1ScopeCoverageTests` (yeni sayılar 631/594/619), `DemoFixtureCommandPostgresTests`, `CrewSuitability*`, `CrewProfileTests` | AUTHORED, **DEFERRED** |

## Açık kalanlar
- Bağımsız QA.
- RAD-006 kimlik geçmişi (IMO temelli).
- Yardım ekran görüntüleri yenilenmedi.

## Bağımsız QA (HEAD 0c8a7f0c) ve düzeltmeler — commit 5113ae66
| # | Bulgu | Karar |
|---|---|---|
| 1 (engelleyici) | `duplicate_imo` denetim izin listesinde yoktu; 409 yerine 503 dönüyordu | **Düzeltildi.** Kod kaydedildi. Yeni statik test, denetim yazan yerel `Fail(status, "code")` yardımcılarını tarıyor. Test MD-04'te de kayıtsız `transition_not_allowed` buldu (ekipman yaşam döngüsü 409 → 503); o da kaydedildi |
| 2 (orta) | Düzenleme sayfasında temel bilgiler kaydedilince dizin düzenleyicisinin sürümü eskiyordu; iki formun kirli bayrağı ortaktı | **Düzeltildi.** Sürüm, alanlar sıfırlanmadan sessizce yenileniyor. Her formun kendi kirli bayrağı var |
| 3 | Tekrarlı IMO kontrolü kiracı genelinde yapılıyor; görünmeyen bir gemide aynı IMO'nun kayıtlı olduğu anlaşılabiliyor (hangi gemi olduğu anlaşılmıyor) | **Kabul.** Bir IMO numarası tek gemiyi tanımlar; yalnız kiracı içi |
| 4 | Değişmeyen kayıt, denetimde IMO değişikliği olarak görünüyordu | **Düzeltildi.** Yalnız değeri değişen alanlar listeleniyor |
| 5 | Sondaki satır sonu veya sekme bağlama limanını reddediyordu | **Düzeltildi** (sunucu ve istemci) |
| 6 | İstemci `ß`'yi `SS`'ye çeviriyordu | **Düzeltildi.** Yalnız ASCII büyütülüyor; sunucu gibi reddediyor |
| 7–8 | Bilgi notları | Kod değişikliği yok |

Doğrulama (gerçek): Persistence `ApiSecurityAuditLiteralCode` + `ControlledDocumentSecurityCode` 7/7. Yeni test düzeltmeden önce kırmızıydı (`EquipmentLifecycleEndpoints.cs: transition_not_allowed`). Domain `VesselRegistryParticularsPolicyTests` 36/36. API `EndpointProfileRegistry` + `S1AuditedWriteArchitecture` 7/7. tsc ve eslint temiz. vitest VesselRegistry 15/15.

Test boşluğu: düzenleme sayfasında önce temel bilgileri, ardından dizin bilgilerini kaydeden bir web testi yok.
