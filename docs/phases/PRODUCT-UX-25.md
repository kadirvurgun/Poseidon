# PRODUCT-UX-25 — RAD-007-S1 sayaç fotoğrafından okuma taslağı

Durum: **AUTHORED + yerel hedefli testler geçti; PG integration DEFERRED; CI/bağımsız QA yok.** Kabul edilmiş iş değildir.
Dal: `feature/product-ux-20261211`. Yalnız yerel commit: repo 25.12.2026'dan beri dondurulmuş (private repo, push/CI yok).

## Teslim edilen davranış
- Backend (c6de8d9e, 17a8511e): `PhotoReadingDraft`. Temiz bir gemi fotoğrafı (dosya revizyonu + SHA-256) MANUAL ölçüm noktasına PENDING taslak olarak bağlanır. YZ okuması katı JSON'dur (READ/UNREADABLE/NOT_PRESENT). Yalnız adı belli bir insan onaylar ya da düzeltir; bu tek bir PHOTO_CONFIRMED okuma oluşturur. Reddetmek gerekçe ister. `ai.vision.enabled` varsayılan olarak KAPALI. EXIF/metin üst verisi olan fotoğraf gönderilmez. YZ kesintisinde taslak PENDING kalır (503).
- Web (bu paket): `PhotoReadingPanel` + `photo-reading-api` (kapalı tel çözümleme). Ölçüm noktaları tablosunda MANUAL nokta için "Fotoğraftan oku" düğmesi var. Kamera konum/cihaz bilgisini her zaman siler (`keepAllowed=false`). Öneri, "YZ önerisi — doğrulanmadı" uyarı rozetiyle gösterilir, asla yeşil görünmez. Değer önceden doldurulur ama düzenlenebilir. Okunamayan veya yanıtsız taslakta sayı gösterilmez. Birim uyuşmazlığında onay kapalıdır. Kapalı ayar, servis yok, yetki yok ve çevrimdışı durumlarının her biri kendi açıklamasıyla gösterilir. Bilinmeyen sonuçta aynı anahtarla yeniden gönderilir. 17 dil kataloğu eklendi.

## Gerçek doğrulama (25.12.2026, yerel)
- `vitest` PhotoReadingPanel (5 yeni vaka), PmsPanels, CameraCapture, i18n: 98 testten 96'sı geçti. Paralel koşuda 2 i18n testi 5 sn zaman aşımına uğradı (`messages.test.ts`, `code-option-labels.test.ts`). Bu iki dosya seri koşuda 20/20 geçti.
- `tsc -b`: exit 0. Değişen dosyalarda `eslint`: temiz.
- `py -m unittest test_i18n_untranslated`: 6/6 OK.
- `dotnet test` Domain `PhotoReadingPolicyTests`: 32/32 geçti.
- `PhotoReadingApiTests` (gerçek PG): **DEFERRED**. `docker info` 20 sn'de yanıt vermedi.
- CI: **yok**, dondurma nedeniyle push edilmedi.

## Açık
- PG integration, tam CI ve bağımsız QA. Bunlar geliştirme yeniden açıldığında yapılacak.
- Sonraki dilimler: RAD-007-S2 (denetim bulgusu taslağı), RAD-008.
