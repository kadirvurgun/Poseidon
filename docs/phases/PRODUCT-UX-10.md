# PRODUCT-UX-10 — OFF-01 çevrimdışı yetki kopyası ve süre sertleştirme (RAD-001-AC6)

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri DEFERRED (Docker yok). Bağımsız QA bekliyor. Push yok (kimlik dalı CI kırmızı).
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC6; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-01.
Commit'ler: a5ab9d3f (backend, migration `20261213030811_OfflineLeaseWindows`), 2c8fc9af (istemci/UI); alt-ajan a8bc5c30.

## Teslim edilenler
- **Kira penceresi geçmişi:** Altı çevrimdışı modülde (crew, daily, work order, safety event, certificate renewal, tug) her kayıt ve yenileme, değiştirilemez `offline.LeaseWindows` tablosuna bir pencere yazar.
  - Replay'de yakalama zamanı o anda geçerli bir pencerenin içinde değilse 409 `offline_capture_outside_lease` döner; kayıt cihazda kalır, hiçbir şey uygulanmaz.
  - Süresi dolmuş aralık, kayıttan önceki zaman ve geçmişi olmayan durum otomatik kabul edilmez.
- **Yetki anlık görüntüsü (crew):**
  - Kopya izin listesi, gemi, verilme ve bitiş zamanı, politika sürümü ve SHA-256 özeti taşır.
  - Replay'de hem verilen kopya hem güncel yetki izin vermeli; vermiyorsa 403 `offline_authority_withdrawn`.
  - Cihazdaki kopya yalnız engeller, yetki vermez.
- **Saat tutarlılığı:** monotonik saat ile duvar saati 2 dakikadan fazla ayrışırsa, saat geri giderse ya da okuma sonlu değilse yazma çevrimiçi yenilemeye kadar kapanır.
- **UI:** crew panelinde beş durumlu yetki rozeti var: açık, süresi doldu, saat uyuşmazlığı, yetkisiz (son kopya tarihiyle), kopya yok. Yetki yoksa yakalama düğmesi pasif. Rozet metinleri 17 dilde.
- **Değişmeyenler:** azami kira süresi değiştirilmedi; yeni kodlar `SecurityEventCodes`'a kaydedildi.

## Sonuçlar ve varsayımlar
- **Geçiş:** bu migration'dan önce yapılmış kayıtların penceresi yok, bu yüzden replay'leri reddedilir. Cihazların yeniden kaydolması ya da yenilemesi gerekir. Geriye dönük doldurma yapılmadı, çünkü boşluğu yeniden yaratırdı.
- **Pencere dışı yakalama:** "inceleme gerekli" yerine reddediliyor. İnceleme kuyruğu ürün kararı bekliyor.

## Doğrulama (birleşik dal, gerçek)
| Kontrol | Sonuç |
|---|---|
| `dotnet build Poseidon.slnx -c Release` + 3 test projesi | 0 hata |
| Domain (tam) | 2596/2596 |
| Persistence `MigrationIdOrdering`, `ApiSecurityAuditLiteralCode`, `RetiredVesselGuard`, `TrainingTypeFixture` | 21/21 |
| API `EndpointProfileRegistry`, `S1AuditedWriteArchitecture`, `WorkspaceMenuLabel` | 8/8 |
| `has-pending-model-changes` | değişiklik yok |
| `test_endpoint_profiles`, `test_s1_audit_contract`, `test_i18n_untranslated` | OK / OK / OK |
| OpenAPI (944 yol) + `api.d.ts` | fark yok |
| `tsc --noEmit` | temiz |
| vitest offline/Offline/Crew/sync/Daily/Tug/WorkOrder/SafetyEvent/i18n | 70 dosya, 591/591 |
| PG: `OfflineLeaseWindowApiTests` ve mevcut altı çevrimdışı PG paketi | AUTHORED / yeniden koşulmadı, **DEFERRED** |

## İnsan kararı bekleyenler
- Azami kira süresi (36–72 saat, modül başına).
- Yetkinin yeniden başlatmadan sonra korunması (PIN veya cihaz kilidi).
- Pencere dışı yakalamanın reddedilmek yerine insan incelemesine gitmesi.
- 2 dakikalık saat toleransı.
