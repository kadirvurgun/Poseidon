# PRODUCT-UX-15 — OFF-08 çevrimdışı çakışma merkezi: gözden geçirici listesi (RAD-002-AC2) + bağımsız QA düzeltmeleri

Durum: **AUTHORED + yerel hedefli testler geçti**. PG entegrasyon testleri yazıldı ama koşulmadı: **DEFERRED** (Docker kullanılmadı). Düzeltmelerden sonra yeniden bağımsız QA yapılmadı. Push yok.
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-002-AC2; plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-08.
Dal: `off08qa` (taban 45d32269). OFF-08 ilk teslim: 36f00fec (backend), 321de28c (UI). QA düzeltmeleri: 558ad863 (backend, migration `20261213145455_OfflineOutcomeVesselResultIndex`), afd0b07e (UI).

## Teslim edilen OFF-08 davranışı
- **Gözden geçirici listesi** (`GET /api/v1/sync/conflicts/review?vesselId=&state=Open|Superseded|Resolved[&offset=]`):
  - Kapsamdaki bir gemide tüm kişilerin çevrimdışı önemli çakışmalarını listeler.
  - Değer içermez: değer, sürüm, enrollment ve çözüm yükü yoktur.
  - Yalnız `sync.conflict.review` hakkı **ve** kaynağın kendi okuma hakkı birlikte varsa o kaynak listelenir.
  - Sorgu kapalıdır: aktör, kiracı veya kaynak seçicisi gelirse 400 döner. Her okuma `SyncConflictReview` olarak denetim izine yazılır.
- **Yalnız okuma:** çözüm, kaydı yakalayan kişinin cihaz anahtarıyla imzaladığı gerekçeli ardıl komuttur. Gözden geçirici çözemez, üzerine yazamaz, atamaz.
- **Kaynaklar:** güvenlik olayı çevrimdışı kaynağı `CreateOnly` olarak gösterilir. Bu kaynak yalnız yeni taslak oluşturur, bu yüzden çakışma oluşmaz.
- **Rozet:** gözden geçiricinin kabuk rozeti, kapsamındaki tüm kişilerin açık çakışmalarını sayar. Yalnız sayı gösterir.
- **Yetki:** `sync.conflict.review` müşteri tarafından ayarlanır (üyelik izni veya kiracı rolünde Settings/Approve). Hiçbir sabit rol paketine dahil değildir.
- **UI:** "Çakışmalarım" / "Tüm çakışmalar (inceleme)" görünümleri ve Open/Superseded/Resolved filtresi var. Satırda kim, ne zaman, yaş ve durum görünür; bağlantı kaynak dikeyine gider. Kişi adı yalnız sunucu `Visible` derse gösterilir.

## QA bulguları ve sonuçlar
| # | Bulgu | Sonuç |
|---|---|---|
| 1 | [major] Rozet ile liste kapsamı uyuşmuyor: rozet tüm aktörleri ve tüm gemileri sayıyor, hedef sayfa ise tek gemide "Çakışmalarım" açıyor | **Düzeltildi.** Yeni uç: `GET /api/v1/sync/conflicts/scope`. Kapalı sorgudur, denetim izine `SyncConflictScope` yazılır. Döndürdükleri: `canReview`, sayım temeli `basis` (`Own` / `AllActors`, rozetle aynı kural), açık çakışması olan kapsamdaki gemiler (gemi başına en çok 100 sayılır, en çok 50 gemi listelenir, fazlası varsa `hasMore`). Adreste `view` yoksa görünüm sunucu yetkisine göre seçilir: gözden geçirici rozetten gelince inceleme listesine düşer. `view=own` açık seçimi korur. Yetki okunamazsa inceleme listesi varsayılan olarak açılmaz. "Gemiye göre açık çakışmalar" özeti diğer gemileri de gösterir; tek tıkla gemi seçilir. |
| 2 | [minor] Ardıl eşleşmesinde `ActorId` yok | **Düzeltildi.** `InState`, rozet ve scope ucu artık ortak `OpenConflictsOf` ile `s.ActorId == o.ActorId` koşulunu da arar. PK/FK yapısı bunu zaten fiilen sağlıyordu; koşul artık açıkça yazılı ve test edildi. |
| 3 | [test] Kaynak okuma hakkı filtresi için PG testi yok; yabancı kiracı vakası iki sonucu da kabul ediyor | **Yazıldı (DEFERRED):** (a) crew okuması olmayan gözden geçirici crew çakışmasını görmez, risk okumasıyla yalnız risk çakışmasını görür; (b) crew okumalı gözden geçirici risk çakışmasını görmez; (c) yalnız inceleme hakkı varsa boş liste, tüm kaynaklar `NotPermitted`, rozet yok; (d) yalnız Deck okumalı gözden geçirici Engine/Noon çakışmalarını görmez, kaynak durumu `Partial`. Yabancı kiracı vakası tek beklenen sonuca indirildi: 200 + boş liste. **Saf testler eklendi ve koştu:** sayfalama belirlenimciliği (aynı `ReceivedAt`, aynı komut kimliği iki kaynakta, offset, tam `hasMore`). |
| 4 | Çözüm yalnız sahibine ait (gözden geçirici çözemez) | **Bilinçli sapma, karar bekliyor.** Çözüm yakalama sahibinin cihaz anahtarıyla imzalanmış ardıl komutudur. Gözden geçiriciye çözme, atama veya yeniden yönlendirme verilmedi. PO kararı gelene kadar böyle kalır. |
| 5 | [minor] Gözden geçirici sorgusu için `(TenantId, VesselId, Result)` indeksi yok | **Düzeltildi.** 8 offline sonuç tablosuna `IX_*_VesselResult` eklendi (EF migration). `has-pending-model-changes` temiz. |
| 6 | "Tüm çakışmalar (inceleme)" anahtarı yetkisi olmayana da görünüyor | **Düzeltildi.** Anahtar yalnız `canReview` ile ya da adres zaten inceleme görünümünü istiyorsa görünür. 403 açıklaması korundu. |
| 7 | [minor] Kaynak bağlantısında kayıt kimliği yok | **Düzeltildi.** Destekleyen dikeylerde kimlik bağlantıya eklenir: günlük kayıt, iş emri, sertifika yenileme ve risk için `?id=`, PTW için `&permit=`. Crew roster, towage plan ve tug operations henüz kayıt adresi desteklemiyor; bağlantı geminin görünümünü açar. Not: günlük kayıtta taban sürümü 0 olan (henüz oluşmamış) taslağın kimliği hedef sayfada "bulunamadı" gösterebilir. |
| 8 | Ad kısıtlıyken `ActorId` (hesap kimliği) gösteriliyor | **Not, değişiklik yok.** Kişi adı yalnız crew kimlik politikası `Visible` derse gösterilir. Hesap kimliği ise denetim izinde de bulunan, takma adlı (pseudonymous) bir sistem kimliğidir ve "kim yakaladı" sorusunun tek değer içermeyen cevabıdır. Gizlenmesi gerekirse bu bir müşteri ayarı olarak eklenmeli. |
| 9 | UI testlerinde 401/404/boş sayfa yok | **Eklendi ve koştu:** inceleme listesinde 401 ve 404, boş sonraki sayfa ("Bu sayfada çakışma yok"), kendi listesinde 404; ayrıca varsayılan gözden geçirici görünümü, anahtarın gizlenmesi, scope hatası ve kayıt bağlantıları. |
| + | OFF-07 QA ek iş: iş emri tamamlama talebi çakışması kanıt çakışmasından ayırt edilemiyor | **Düzeltildi.** İş emri satırının `ResourceKind` alanı kapalı işlem kodudur (`work-order.execution-evidence.v1` / `work-order.completion-request.v1`). Kendi listesi ve gözden geçirici listesi bunu taşır; strict decoder yalnız bu iki kodu kabul eder. UI "İş emri kanıtı · Kanıt kaydı" veya "İş emri kanıtı · Tamamlama talebi" gösterir. `WorkOrderCompletionRequestApiTests` içine tür doğrulaması eklendi (PG, DEFERRED). |

## Çalıştırılan komutlar ve gerçek sonuçlar
Ortam: repo içi SDK (`.tools/dotnet`). `frontend/node_modules` product-ux worktree'sine junction.
- `dotnet build Poseidon.slnx -c Release` → **0 hata, 0 uyarı**.
- `dotnet ef migrations has-pending-model-changes ... --no-build` → "No changes have been made to the model since the last migration."
- `dotnet test --project tests/Poseidon.Api.Tests ... --filter-class SyncConflictCenterProjectionTests --filter-class EndpointProfileRegistryTests --filter-class WorkspaceBadgePolicyTests` → **18/18 geçti**, 0 başarısız.
- `py scripts/test_endpoint_profiles.py` → 6 test OK. `py scripts/test_s1_audit_contract.py` → 1 test OK.
- `scripts/export_openapi.py` ile OpenAPI dışa aktarıldı (957 yol). Ardından `npm run generate:api` çalıştırıldı. Değişiklik yalnız ekleme: scope ucu ve şemaları.
- `npx tsc -b` → hata yok. Değişen 4 dosyada `npx eslint` → temiz.
- `npx vitest run ConflictCenterWorkspace.test.tsx sync-conflict-center-api.test.ts offline-chaos.test.ts` → **3 dosya, 43/43 geçti**.
- `py scripts/i18n_untranslated.py` → 17 locale, **0 eksik**, 0 fazla anahtar. Bu paket yeni çevrilmemiş değer eklemedi; ConflictCenter önekindeki önceden var olan sayılar değişmedi.
- `py scripts/test_regression_inventory.py` → 15 testten 1'i başarısız: `api_path_removed /api/v1/invitations/accept`. **Bu paketle ilgisiz ve önceden var:** HEAD'deki `openapi.v1.json` dosyasında da bu yol yok, backend'de de rota yok.

## DEFERRED / açık
- PG entegrasyon testleri (Docker yok; CI'da koşacak):
  - `Reviewer_sees_crew_and_risk_conflicts_only_with_their_ordinary_read_rights_and_the_landing_scope_matches_the_badge`
  - `Deck_only_daily_reviewer_never_sees_engine_or_noon_conflicts`
  - sıkılaştırılmış `Reviewer_never_sees_another_vessel_or_tenant_and_needs_the_review_right`
  - önceki OFF-08 PG vakaları
  - `WorkOrderCompletionRequestApiTests` tür doğrulaması
  - EF `GroupBy` + ilişkili `Any` çevirisinin PostgreSQL'de doğrulanması da bu vakalara bağlı.
- Bağımsız QA tekrarı, tam frontend/backend suite, Playwright: büyük paket kapısında yapılacak.
- QA-4 (gözden geçiricinin çözme/atama yetkisi): PO kararı bekliyor. QA-8 (hesap kimliğini gizleme ayarı): gerekirse müşteri ayarı olarak eklenecek.
- Crew roster, towage plan ve tug operations için kayıt adresi (`?id=`) desteği yok.
