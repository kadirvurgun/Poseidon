# SCREENS-WAVE-2 — eksik analiz ekranları, ikinci dalga (yalnız okuma)

**Durum:** CI_GREEN_UAT_DEPLOYED, kabul edilmedi. Canonical sayım değişmez (114/121 iş, 932/970 SP).

Dal `integration/full-screens-2-20261204` (taban: dalga 1, PR #61). "Açıldı" = rota, sunucu yetkisi, gerçek kayıt ve kılavuz var; alan bütünlüğü ve PO kabulü değil. Çoğu kısmi ekran, kaynağı olmayan bölümü "yapılandırılmadı" gösterir.

| Paket | Ekran | Rapor |
|---|---|---|
| Uyum 1 (mevzuat kütüphaneleri, değişiklik) | 23 | `SCREENS-COMPLIANCE-1.md` |
| Filo ve Operasyonlar | 17 | `SCREENS-READONLY-A.md` |
| Doküman, Platform, Yönetim, Sistem | 9 | `SCREENS-READONLY-B.md` |
| Uyum 2 (PSC, ISPS, BWM, sertifikasyon, kontroller) | 16 | `SCREENS-COMPLIANCE-2.md` |
| Emniyet, Risk ve Acil Durum (yalnız okuma) | 14 | `SCREENS-SAFETY-READONLY.md` |

Yeni yazma ucu, migration, yetki yok; S1 kapsamı dalga 1 ile aynı. Yeni uçlar yalnız GET: `/api/v1/regulatory-screens/{screen}` ve `/api/v1/hse/` altında 5 okuma.

## Doğrulama (yerel, 04.12.2026, Windows, Docker kapalı)

Release build 0 hata/0 uyarı; Domain 1783, Persistence 199, API 551 (Integration hariç) geçti; typecheck ve lint temiz; `vitest run src` 3323 geçti; kılavuz üretici 14/14. PostgreSQL testleri, üretim derlemesi, tarayıcı yolculuğu, script testleri: bu dalda koşmadı (DEFERRED). Yeni EF sorguları gerçek PostgreSQL'de henüz çalışmadı.

## Açık

Bağımsız QA, CI, UAT, TR/EN dışı dillerin ve kılavuzların insan incelemesi, PO kabulü. Kayıt altyapısı olmadığı için açılmayan ekranlar paket raporlarında. Emniyet paketinin "Değişiklik Yönetimi" ekranı (`feature/screens-safety`) bu dalgada yok: S1 kapsamına 7 işlem eklenmesi kullanıcı kararı bekliyor.

## Bağımsız QA, `7684d540`: ACCEPT-WITH-NOTES, koşullu (04.12.2026)

- Düzeltildi: LPG gemisinin petrol tankeri sayılması; imhası onaylanmış belgenin yürürlükte veya açık iş görünmesi; kural revizyonu ve nitelendirme satırlarının `applicability.read` olmadan görünmesi (artık listelenmez, ekranda söylenir); tip ekranlarında eşleşmeyen gemi varken sayıların kesin görünmesi; gerekçe satırında ölçüt yolunun eksikliği. Son ikisinin testi sonradan eklendi (aşağıda).
- Açık: pano okumaları tek `CommandDashboardRead` koduyla denetlenir, ekran adı yazılmaz; sertifika kısaltmaları (ör. SMC) kod ekranlarına eşleşmez; gereksinim sayfası ve yenileme okumalarının gerçek veriyle süresi ölçülmedi.
- Bağımsız yeniden kontrol: dalga 2 `03507744` ACCEPT, dalga 1 düzeltmesi `230d47d8` ACCEPT; ikisi de yeşil CI şartıyla. PostgreSQL testleri bekliyor.
- QA sonrası: `CommandScreenPolicyTests` (gemiyle sınırlı kullanıcı, aynı izinlerle bile şirket geneli üç pano ve mevzuat ekranlarını açamaz; tip ekranı sayıları eşleşmeyen gemi varken kısmi) ve gerekçe yolu doğrulaması eklendi. Kısmi işareti davranış değişmeden `VesselTypeReader.LowerBounds` içine taşındı; bu küçük kod taşıması bağımsız QA görmedi.

## Emniyet okumaları eklendikten sonra (04.12.2026, yerel)

- `Dev022_search_label_map_matches_frontend_tr_en_catalog` bu dalda CI'da düşecekti: pano anahtarları kayıt defterine taşınmıştı, test yalnız düz yazılmış anahtarları okuyordu ve rakamlı anahtarı (`psc-readiness-2026`) tanımıyordu. Test artık kayıt defterini de okur ve veritabanı istemeyen `WorkspaceMenuLabelTests` sınıfında yerelde koşar. Etiketler doğruydu, ürün kodu değişmedi.
- Release build 0/0; API 556, Domain 1789, Persistence 200 (Integration hariç); vitest `src` 3387. PostgreSQL testleri DEFERRED.
- Bağımsız QA `73b11b32`: ACCEPT-WITH-NOTES, yeşil CI şartıyla. Gizlilik, yetki ve S1/migration/yetki değişikliği bulgusu yok.
- QA sonrası düzeltildi (yeniden kontrol `3c6acab6`: ACCEPT-WITH-NOTES, yeşil CI şartıyla): kusur bildirimi incelemeden sonra değişmişse eski "etkili" sonucu gösterilmez, "bekliyor" olur; okunamayan tek kayıt emniyet bariyeri, filo ve kişisel katkı okumalarını düşürmez, ilgili kaynak "bilinmiyor" olur. API 558 geçti.
- Açık: kontrol durumu okumasında okunamayan tek kayıt o sayfayı 500 yapar (ortak projeksiyon, mevcut kalıp; olası tetik eski sürüme dönüş); aksiyon numarası sorgusunda üst sınır yok; kontrol durumu okumasının gerçek veriyle süresi ölçülmedi; gemi seçici yalnız ilk 25 gemiyi gösterir (mevcut kalıp); kaptan kararındaki saklı durum gizli olaylardan etkilenebilir, aynı bilgi kalkış onayı ekranında aynı yetkiyle zaten görünür.
- QA'nın yerelde kırmızı gördüğü denemeler: `offline-shell-build.test.ts` 9, `test_bundle_object_root` 2, beş Node betik paketi. Aynı dosyalar CI koşusu 47236882663 içinde (`57747649`, Linux, Node 26) geçti; yerel neden ortam farkı, kesin sebep tek tek doğrulanmadı.

## CI `34329baa` kırmızı, `de111e58` yeşil (04.12.2026)

- `34329baa`: iki yeni PostgreSQL testi iki koşuda da düştü; testler yanlıştı (belge, zorunlu zincir kaydı olmadan ekleniyordu; seed'de bulunan taslak kontroller yok sayılıyordu). Ürün kodu değişmedi.
- `de111e58`: push 47296828743 ve PR 47296835394 dört işte yeşil. UAT'ye dağıtıldı (`UAT-DEPLOY-01.md`).
- Açık: birleştirme öncesi `de111e58` için QA kararı (son karar `3c6acab6`; sonrası belge, birleştirme ve test düzeltmesi), PO kabulü.
