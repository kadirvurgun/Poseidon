# PRODUCT-UX-11 — OFF-02 ortak senkron şeridi ve kayıt ekranlarının çevrimdışı kabuk kapsamı (RAD-001-AC1)

Durum: **AUTHORED + yerel hedefli testler geçti**. Bağımsız QA bekliyor. Playwright çevrimdışı yolculuğu DEFERRED (OFF-10). Push yok (kimlik dalı CI'ı bekleniyor).
Kaynak: `docs/requirements/po-rad-20261210.md` RAD-001-AC1 (AC4/AC7 için UI temeli); plan `docs/analysis/rad-001-002-gap-20261213.md` OFF-02.
Commit: a0fb15be.

## Teslim edilenler
- **`OfflineSyncStrip`** (`frontend/src/product/OfflineSyncStrip.tsx`) şu bilgileri gösterir:
  - bağlantı durumu,
  - son senkron zamanı (sunucunun `serverTime` değeri; cihaz saati kullanılmaz),
  - bekleyen, çakışan ve reddedilen kayıt sayıları.
- **Şeridin durumları:** senkron, bekliyor, çakışma, reddedildi, bilinmiyor, çevrimdışı, çevrimdışı-bilinmiyor.
  - Zaman yoksa veya ayrıştırılamıyorsa şerit asla "senkron" görünmez.
  - Kuyrukta kayıt varsa "kaydedildi" denmez.
- **Şeridin kullanıldığı yerler:** crew, römorkör ve günlük (öğle raporu, güverte ve makine günlüğü) çevrimdışı panelleri. Metinler 17 dilde.
- **Service worker** (`frontend/public/offline-shell.js` `scopedRoutes`): aşağıdaki kayıt ekranları çevrimdışı yenilemede genel kabuğa düşer. Bütün sorgu değerleri tek ve küçük harfli GUID olmak zorundadır.
  - iş emri `/app/work-order-center/{gemi}[?id]`
  - sertifika merkezi `/{gemi}[?id]`
  - yenileme `/{gemi}[?id|certificateId]`
  - crew sertifikaları `/{gemi}`
  - risk `/{gemi}[?id]`
  - emniyet olayları `?vessel[&event]`
  - römorkör operasyon geçmişi ve çevrimdışı ekranı `?vessel[&job]`
  - iş izni ekranları `?vessel[&permit]`
- **SW'nin reddettikleri:** sayfalama, filtreler, plan seçicileri, yinelenen veya fazla anahtarlar, büyük harfli veya bozuk kimlikler, POST ve navigasyon dışı istekler. Bunlara SW karışmaz. Yanıtlar ve sorgu içeren adresler önbelleğe hiç yazılmaz.
- **Test düzeneği:** `offline-shell-build.test.ts` düzeneğinde özet girdisi kopyalanıyor. Bu sayede kabuk testleri yerel Node 22'de de koşuyor; önceden 9 test yalnız ortam farkı yüzünden kırmızıydı.

## Varsayımlar
- **"Son senkron" tanımı:** cihazın sunucudan aldığı son çevrimdışı bağlamın sunucu zamanıdır. Crew panelinde bu bağlam yoksa son yetki kopyasının `issuedAt` değeri kullanılır.
- **Şeridin rolü:** şerit kalıcı olduğu için her durumda `role="status"` taşır, `alert` kullanılmaz. Dikkat durumları `data-state` ve kenar rengiyle gösterilir.
  - Mevcut sözleşme korunur: uzlaştırma hatası panelde uyarı üretmez.
  - Panellerin kendi uyarıları aynen sürer.
- **Doküman rotası:** henüz yok. OFF-04 kendi rotasını `scopedRoutes` listesine ekler.

## Doğrulama (gerçek, yerel)
| Kontrol | Sonuç |
|---|---|
| `npx tsc -b --pretty false` | 0 |
| eslint (değişen dosyalar, `--max-warnings 0`) | 0 |
| `py scripts/i18n_untranslated.py` | missingKeys 0 / extraKeys 0 (17 dil) |
| vitest: OfflineSyncStrip, offline-shell-build, OfflineAuthorityBadge, crew/tug/daily offline panelleri ve senkron, OfflineQueueSummary, offline-chaos, i18n, help | 23 dosya, 1260/1260 |
| vitest OfflineApplicationPanel (2 yeni bağlantı testiyle) | 24/24 |
| Playwright çevrimdışı yenileme | **DEFERRED** (OFF-10 harness) |
