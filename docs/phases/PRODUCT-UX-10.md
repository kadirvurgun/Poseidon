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

## QA düzeltmeleri (bağımsız QA, 13.12.2026)
Bağımsız QA açık bir fail-open yolu bulmadı; aşağıdaki kusurlar düzeltildi. Migration `20261213042144_OfflineLeaseWindowProvenance` (`LegacyDerived` sütunu).

- **Eski kayıtlar (ORTA):** `20261213030811` öncesi kayıtların penceresi yoktu; ellerindeki dürüst yakalamalar yenilemeden sonra bile sonsuza dek 409 alıyordu.
  - Ham SQL ile geriye dönük doldurma yapılmadı.
  - Altı modülün hepsi son `Enrolled`/`Renewed` yaşam döngüsü olay zamanını kendi tablosunda tutar ve `ExpiresAt` aynı istekte yazılır. Bu yüzden geçerli pencere `[son verilme olayı, ExpiresAt)` olarak bilinebilir. Bilinemeyen modül yok.
  - Yenilemede bu pencere, `ExpiresAt` üzerine yazılmadan **önce**, normal denetimli `SaveChanges` yolundan kaydedilir: `LegacyDerived=true`, `(modül, kayıt)` başına deterministik kimlik. Eşzamanlı türetme birincil anahtarda çakışır; satır sürümü yenileme yarışını engeller.
  - Replay, geçmişi olmayan kayıtta aynı türetmeyi yalnız bellekte kullanır ve satır yazmaz.
  - Crew eski penceresinin yetki listesi `RequiredGrants` olarak kaydedilir, çünkü kayıt ve yenileme `Owner()` → `ReplayRights` ile tam bu kümeyi zorunlu kılar. Özet olarak politika özeti yazılır; o anki yetki özeti bilinmez.
  - Son verilmeden önceki eski pencereler yeniden kurulmaz; bunlara düşen yakalamalar reddedilmeye devam eder (fail-closed).
  - OFF-01'in ilk sürümüyle yenilenmiş eski kayıtların yenileme öncesi penceresi zaten kaybolmuştur; bu düzeltme onu geri getirmez.
- **İstemci kodları (ORTA):** 409 `offline_capture_outside_lease` ve 403 `offline_authority_withdrawn` altı modül istemcisinde terminal "reddedildi" durumuna eşlenir.
  - Kayıt mühürlü kayıtta ret işaretiyle cihazda kalır ve yeniden gönderilmez.
  - Kullanıcıya açık "cihazda tut / at" seçimi sunulur.
  - Pilot yolculuğu bu durumu `refused` olarak sınıflar.
  - Metinler 17 dilde; `problem.codes` girdileri eklendi.
- **Rozet (DÜŞÜK):** kira `closed` durumunun kendi metni var; "bu cihazda kopya yok" yalnız gerçekten kopya yokken gösterilir. Yakalama düğmesi yetkiyle birlikte kira durumuna da bağlıdır.
- **Yorumlar (DÜŞÜK):** `OfflineLeaseWindows.cs` artık ne zorlandığını doğru anlatıyor.
  - Crew dışındaki beş modülde pencere başına `AuthorityDigest` replay'de okunmaz; yetki kayıt düzeyinde özet eşitliğiyle bağlanır (`EnrollmentCurrent`/`Fresh`/`Matches`).
  - Tug bu sütuna `PolicyDigest` yazar.

### Bilinen sınırlamalar (bu pakette değil)
- **Cihaz saati kayması:** istemciler `capturedAt` değerini cihazın duvar saatinden damgalar. Yenileme sınırlarında saat kayması dürüst yakalamaları reddedebilir. Planlanan çözüm sunucuya göreli yakalama zamanıdır.
- **Saklama yolu yok:** `offline.LeaseWindows` yalnız eklemeli ve saklama/silme yolu yok. Bu, gizlilik/saklama temel çizgisi açık maddesidir.
- **Crew 403 yolu:** 403 `offline_authority_withdrawn` yalnız verilen kopya ile güncel yetki farklıyken erişilebilir. Güncel yetki düşünce `Owner()` normalde önce 404 döner.
