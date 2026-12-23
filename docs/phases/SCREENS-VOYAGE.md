# SCREENS-VOYAGE: Vardiya devri, sefer ve varış değerlendirmesi kayıtları

Dal: `feature/screens-voyage`, taban `integration/full-screens-3-20261204` (34329baa). Durum: **AUTHORED_UNVERIFIED**. PostgreSQL testleri yazıldı, çalıştırılmadı (**DEFERRED**). Bağımsız QA ve CI yapılmadı.

Kaynak: 60.01 paragraf 305-313 ve 693-717 (vardiya devri §11, sefer, varış), 13.05 ekran sözleşmeleri `watch-handover`, `voyage-live`, `arrival-readiness`. Eksik listesi: `docs/phases/SCREENS-READONLY-A.md`.

## Çalışan davranış (kodda; gerçek PostgreSQL üzerinde doğrulanmadı)

1. **Vardiya devri.** Devreden zabit taslağı hazırlar ve sunar (DRAFT, OFFERED). Başka bir hesap kabul eder veya gerekçeyle geri gönderir (ACCEPTED, RETURNED). Kabulde daimi emirlerin okunduğu işaretlenir. Kabul edilen sürüm değişmez; düzeltme yeni sürümdür ve iki imza yeniden gerekir. Kaydı herhangi bir zamanda kaydeden, sunan veya düzelten hesap (önceki bir kabulden önce olsa bile) kabul edemez ve geri gönderemez; uygulama ve veritabanı tetikleyicisi bunu ayrı ayrı reddeder. Sunma, kabul, geri gönderme ve düzeltme tek bir insan üyeliği ister; yapay zekâ veya servis hesabı yalnız taslak kaydedebilir.
2. **Sefer.** Elle girilen sefer numarası, limanlar ve planlanan saatler. Gerçekleşen kalkış ve varış ayrı tutulur; değişiklik gerekçe ister. Her adım yeni bir sürümdür. Canlı konum `NOT_CONFIGURED` kalır.
3. **Varış değerlendirmesi.** Seferin tek bir sürümüne bağlıdır ve değişmez. Sonuç yalnız BLOCKED veya REVIEW_REQUIRED olur, READY yoktur. Onaylı varış kontrol listesi olmadığı için bu madde her değerlendirmede açık (UNKNOWN) kalır. Kaptan yalnız HOLD veya DENY kaydeder. RELEASE 422 `arrival_release_closed` döner ve veritabanında da saklanamaz. Kalkış kararı okunmaz, kalkış ataması varış kararını açmaz. Sefer değişince eski değerlendirme ve karar "güncel değil" olur.

`production-home` (sefer) ve `master-dashboard` (devir) aynı kayıtları gösterir. `command-bridge` ekranında gemi konumu yapılandırılmamış kalır.

## Yeni uçlar

Hepsi `/api/v1/vessels/{vessel}` altında ve yalnız gemi (tug değil) içindir. Yazmalar CSRF, Idempotency-Key ve beklenen sürüm ister. Profil: GET NATIVE-READ-1, POST NATIVE-COMMAND-1.

| Uç | Yetki |
|---|---|
| GET `watch-handovers`, `watch-handovers/{id}` | operations.watch.read |
| POST `watch-handovers` | operations.watch.prepare |
| POST `watch-handovers/{id}/state` | operations.watch.prepare veya operations.watch.accept |
| GET `voyages`, `voyages/{id}` | operations.voyage.read |
| POST `voyages`, `voyages/{id}/state`, `voyages/{id}/actuals` | operations.voyage.write |
| GET `arrival-assessments` | operations.arrival.read + operations.voyage.read |
| POST `voyages/{id}/arrival-assessments` | operations.arrival.assess |
| POST `arrival-assessments/{id}/decisions` | operations.arrival.decide + `ArrivalDecision` kapsamlı Master ataması |

Sekiz yeni yetki hiçbir rol paketinde değildir; ayrıca verilmelidir. Migration: `20261204074016_VoyageRecords` (`ship` şemasında altı tablo, değişmezlik ve görev ayrılığı tetikleyicileri). Sentetik örnekler yalnız taslaktır (`VoyageRecordFixtures`).

## S1 sözleşmesi: her yazma için başarılı (2xx) HTTP testi

`contracts/security/s1-current-scope.v1.json` yedi girdi aldı (322/312/337). Testler `DirectoryWorkspaceTests` sunucusunda, `VoyageRecordTests.cs` dosyasındadır; `Accepted(...)` çağrıları 200 bekler.

| operationId | Başarılı HTTP testi |
|---|---|
| WatchHandoverSave | `Handover_is_accepted_only_by_another_account_and_is_corrected_by_a_new_revision` |
| WatchHandoverState | aynı test (OFFER, RETURN, ACCEPT, CORRECT) |
| VoyageSave | `Voyage_keeps_plan_and_actual_times_apart_and_reports_no_live_position` |
| VoyageState | aynı test (PLAN) |
| VoyageActualRecord | aynı test (DEPARTURE) |
| ArrivalAssessmentRecord | `Arrival_assessment_belongs_to_one_voyage_revision_and_release_stays_closed` |
| ArrivalDecisionRecord | aynı test (HOLD) |

Hiçbir zaman başarılı olamayacak bir işlem eklenmedi: RELEASE ayrı bir işlem değildir, `ArrivalDecisionRecord` HOLD ve DENY ile tamamlanır. `VoyageRecordAuditContractTests` bu satırların kaydedicinin önce/sonra kuralını geçtiğini veritabanı olmadan sınar. Gerçek gözlem CI'da oluşacaktır.

## Doğrulama

04.12.2026, yerel, Docker olmadan:

| Kontrol | Sonuç |
|---|---|
| `dotnet build -c Release` | 0 hata, 0 uyarı |
| Domain.Tests | 1807/1807 |
| Persistence.Tests (Integration hariç) | 206/206 |
| Api.Tests (Integration hariç) | 564/564 |
| `tsc -b` ve değişen dosyalarda eslint | hatasız |
| vitest: sefer, komuta panosu, mürettebat planı, denetim sözlüğü, yardım ve i18n (20 dosya) | 1201/1201 |

Migration modeli `has-pending-model-changes` ile son şema değişikliğinden sonra karşılaştırıldı: fark yok.

DEFERRED:

- `VoyageRecordTests` ve güncellenen diğer PostgreSQL testleri (`Category=Integration`).
- Migration'ın ve tetikleyicilerin gerçek veritabanında uygulanması; EF sorgularının PostgreSQL'de çalışması.
- S1 kaydedicisinin yedi işlemi gerçekten gözlemesi (CI).
- Tam vitest paketi (yarıda durduruldu, sonuç yok) ve Playwright.

## Yapılmayanlar

- Uzman onaylı varış kontrol listesi ve varış kuralı yok; serbest bırakma kapalı.
- Onaylı kapatma kuralı yok; sefer kapatılamaz.
- Canlı konum (AIS, sensör), ETA hesabı ve liman kataloğu yok; liman adı serbest metindir.
- Devir kaydı dinlenme saatleri, görev planı, teknik durum veya seferle eşleştirilmez. Hesaplar personel kaydına bağlı değildir; kabul, göreve uygunluk kanıtı değildir.
- Çevrimdışı yazma yok.
- Varış maddelerinin kaynak yetkisi bileşen bazındadır. Teknik bileşen beş okuma yetkisini (`equipment`, `maintenance`, `workorder`, `defect`, `spare`), yasal bileşen sertifika ve kanıt okuma yetkilerinin hepsini ister; biri eksikse bileşenin tamamı "Erişim gerekli" görünür.

## Bağımsız QA düzeltmeleri (dalga 3, 04.12.2026)

- **F1, varış değerlendirmesi:** saklanan maddeler kaydeden kişinin yetkisiyle okunur. Artık her okumada bir bileşenin sonucu, nedeni ve sayısı yalnız okuyan kişinin o kaynağı şu anda okuma yetkisi varsa döner; yoksa bileşen bir kez `accessRequired` olarak, boş değerlerle görünür. Genel BLOCKED / REVIEW_REQUIRED durumu görünür kalır. Kaynak bilgilerini kapsayan `hash` yanıttan çıkarıldı.
- **F1, gizli bildirimler:** değerlendirme yalnız NAMED bildirimleri okur; sınır ve durum da onlardan hesaplanır. Emniyet bileşeni her zaman `CONFIDENTIAL_REPORTS_NOT_INCLUDED` (UNKNOWN) maddesini taşır ve hiçbir zaman PASS olmaz.
- **F3:** OFFER, ACCEPT, RETURN ve CORRECT tek bir insan üyeliği ister (403 `human_actor_required`). Yanıtlara `canSign` eklendi; imza atamayan hesaba eylem gösterilmez.
- **F4:** yazar denetimi son ACCEPT adımından sonrasıyla sınırlı değildir. Tetikleyici işlevi `20261204092035_CumulativeDecisionAuthors` ile yenilendi.
- Testler: `VoyageRecordPolicyTests`, `DecisionActorPolicyTests` (veritabanısız) ve `VoyageRecordTests` içinde üç kişilik devir, insan üyeliği ve yedi okuyuculu önce/sonra karşılaştırması. PostgreSQL testleri yazıldı, çalıştırılmadı (**DEFERRED**).
