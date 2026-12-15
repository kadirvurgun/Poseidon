# PRODUCT-UX-03 — Römorkör ve operasyon kayıtları tüm gemiler grid'i (OP-05, 12.12.2026)

Kaynak: `docs/analysis/product-ux-gap-20261211.md` §2.2 ve §3 (OP-05). Dal: `feature/product-ux-20261211`.

Durum: **yerel olarak doğrulanmış alt paket, PUSH EDİLMEDİ.** Kimlik taban dalının (`feature/local-identity-20261209` @ 255a065f) CI'ı kırmızı (bkz. handoff). CI, bağımsız QA ve PostgreSQL entegrasyon testleri bekleniyor. Bu bir canonical sprint kapısı değildir.

## Teslim edilen davranış

### Römorkör (e34eae61 API, 8a2602d6 web)
- `GET /api/v1/tug-jobs` (`TugFleetJobs`, NATIVE-READ-1):
  - Okuyucunun kapsamındaki bütün römorkörlerin işlerini verir. `?vesselId=` ile tek römorkörün işlerini verir.
  - Süzgeçler: `state`, `priority`, `q`. Sorgu anahtarları kapalıdır; bilinmeyen anahtar 400 döner.
  - Bilinmeyen, gemi (römorkör olmayan) ya da başka kiracıya ait römorkör tek bir genel 404 alır. Römorkör okuma izni olmayana 403 döner.
  - En fazla 200 satır gelir; fazlası varsa `truncated` alanı söyler.
  - Satır yalnız talepte girilen bilgiyi taşır: iş no, durum, öncelik, tip, yardım edilen gemi, istenen pencere ve eksik alan sayısı.
  - Hazırlık, çakışma ve plan kanıtı yalnız tek römorkör panosunda ve iş kaydında kalır. Liste hiçbir işi hazır göstermez.
  - `fleet` alanı römorkörleri sunucuda hesaplanan `tug.write` yetkisiyle verir.
- Web (`TugFleet.tsx`, `TugJobGrid`/`TugVesselGrid`), römorkör seçmeden açılışlar:
  - İş panosu: işler grid'i. Satır iş kaydını açar. **Yeni**, iş açılabilecek römorkörü sorar.
  - Römorkaj planı, risk ve brifing, yürütme, atama/hazırlık: tüm römorkörlerin gönderilmiş işleri. Satır, işi kendi römorkörü üzerinde açar.
  - Römorkör merkezi, ekipman hazırlığı, günlük, havuzlama, geçmiş, çevrimdışı ve demo: römorkör listesi.

### Yakıt/ikmal ve liman faaliyeti/SOF (fa3ef5f6, alt-ajan)
- `GET /api/v1/fuel-bunker-logs` ve `/port-activity-sof` uçlarında `vesselId` artık isteğe bağlı. Verilmezse bütün gemilerin güncel kayıtları gelir (sayfa başına 25).
- Her geminin satırları o geminin kendi `Current(...)` kontrolünden geçer.
- Sayfa yanıtına iki alan eklendi:
  - `fleet`: okuyucunun gemileri.
  - `coverage`: listenin kesildiğini veya satır gizlendiğini bildirir.
- **Karar:** Tek gemi listesi, bağlı kaynağı gizlenmiş bir kayıtta sayfanın tamamını 403 ile reddeder. Tüm gemiler listesinde bu durumda yalnız o geminin satırları saklanır ve `ShipOperationsWithheld` notu gösterilir. Böylece tek bir gemi bütün listeyi kilitlemez.
- Okuyucunun yetkisi değişirse ya da denetim kaydından sonraki kontrol başarısız olursa sayfanın tamamı yine 403 alır.
- Web: `ShipOpsFleet.tsx` ortak grid'i kullanır. **Yeni** gemi sorar ve `?new=1` ile o geminin formunu açar.

### Öğle raporu, güverte ve makine günlüğü (159f456e API, 953a8c0b web, alt-ajan)
- Yeni uç: `GET /api/v1/{noon-reports|deck-daily-logs|engine-daily-logs}/fleet`. Profil kaydına NATIVE-READ-1 olarak 3 giriş eklendi.
- Mevcut liste ucu değişmedi, çünkü kayıt DTO'su idempotency makbuzlarında saklanıyor.
- Mod kapısı aynı: `mode.cross` yoksa yalnız gemiler görünür. En fazla 200 satır gelir.
- İnceleme durumu hiçbir zaman yeşil görünmez. Gösterilen metinler: "İnceleme kaydedilmedi" ve "İnceleme kaydedildi (doğrulama değildir)".

### Bilerek değiştirilmeyenler
Sefer, varış, çevre, yük, COLREG ve vardiya devri sayfaları `CommandDashboardWorkspace` gemi panolarıdır, salt okunurdur. Gemisiz açılışta tasarımlı "Filom" kart listesini gösterirler ve gemi başı pano olarak kalırlar (handoff kararı).

17 dil metni ve TR/EN yardım ("Başlamadan önce" bölümleri) güncellendi.

## Doğrulama (yerel, 12.12.2026, birleşik dal f1bd8351)

| Kontrol | Sonuç |
|---|---|
| API + test projesi Release build | 0 hata, 0 uyarı |
| EndpointProfileRegistryTests | 4/4 |
| test_endpoint_profiles, test_s1_audit_contract | OK |
| OpenAPI birleşik build'den yeniden üretildi | birleşik dosyayla aynı |
| tsc | 0 hata |
| eslint (değişen dosyalar) | temiz |
| Vitest: günlük raporlar, gemi operasyonları, römorkör, römorkaj, saha operasyonları, yardım, i18n | 52 dosya, 1412/1412 |
| Vitest: TugFleet | 6/6 (iki koşu) |
| PG: `Fleet_tug_job_list_*`, `Ship_operation_list_without_a_vessel_*`, `Daily_report_fleet_list_*` | **DEFERRED** (Docker yanıt vermiyor) |

## Açık konular
- Push, CI ve bağımsız QA bekliyor: kimlik dalının CI'ı kırmızı.
- PostgreSQL testleri çalıştırılmadı (DEFERRED).
- Yardım ekran görüntüleri yenilenmedi.
